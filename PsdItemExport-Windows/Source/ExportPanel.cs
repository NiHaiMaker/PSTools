using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed partial class ExportPanel : UserControl
{
    readonly ToolContext context;
    readonly string settings;
    readonly NumericUpDown width = new NumericUpDown { Minimum = 1, Maximum = 64, Value = 2, Name = "StrokeWidth" };
    readonly NumericUpDown pad = new NumericUpDown { Minimum = 0, Maximum = 128, Value = 2, Name = "PaddingWidth" };
    readonly TextBox hex = new TextBox { Text = "#000000", MaxLength = 7, Name = "StrokeColor" };
    readonly CheckBox skip = new Ui.Check { Name = "SkipBackground", Text = "跳过铺满画布的完全不透明底层", Checked = true };
    readonly CheckBox stroke = new Ui.Check { Name = "UseStroke", Text = "外描边", Checked = true };
    readonly CheckBox usePadding = new Ui.Check { Name = "UsePadding", Text = "透明留白", Checked = true };
    readonly CheckBox fixedCanvas = new Ui.Check { Name = "UseCanvas", Text = "固定画布" };
    readonly NumericUpDown canvasWidth = new NumericUpDown { Minimum = 1, Maximum = 8192, Value = 512, Name = "CanvasWidth" };
    readonly NumericUpDown canvasHeight = new NumericUpDown { Minimum = 1, Maximum = 8192, Value = 512, Name = "CanvasHeight" };
    readonly ComboBox fit = new Ui.Choice { Name = "CanvasFit", DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox outputMode = new Ui.Choice { Name = "OutputMode", DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox output = new TextBox { Name = "OutputRoot", ReadOnly = true };
    readonly Label hint;
    readonly Label status;
    readonly LinkLabel open;
    readonly Button swatch;
    readonly Panel fields;
    string result;
    string lastDirectory = "";

    public ExportPanel(ToolContext context)
    {
        this.context = context;
        settings = Path.Combine(context.DataRoot, "PsdItemExport", "options.txt");
        BackColor = Ui.Bg;
        ForeColor = Ui.Ink;
        Size = new Size(764, 449);
        Font = new Font("Microsoft YaHei UI", 9.5f);
        fields = new Panel { Dock = DockStyle.Fill, Size = Size };
        Controls.Add(fields);
        var presetBar = BuildPresetBar();
        var style = Group("描边与留白", "stroke");
        var canvas = Group("画布设置", "canvas");
        var directory = Group("输出目录", "folder");
        fields.Controls.AddRange(new Control[] { style, canvas, directory });

        stroke.SetBounds(19, 61, 88, 36);
        style.Controls.Add(stroke);
        var widthBox = Number(style, width, "描边宽度");
        var padBox = Number(style, pad, "透明留白");
        var colorBox = Ui.Field();
        swatch = new Button { Left = 9, Top = 8, Width = 20, Height = 20, FlatStyle = FlatStyle.Flat,
            BackColor = Color.Black, Cursor = Cursors.Hand, AccessibleName = "选择描边颜色" };
        swatch.FlatAppearance.BorderColor = Ui.Edge;
        swatch.Click += delegate {
            using (var dialog = new ColorDialog { FullOpen = true, Color = swatch.BackColor }) {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    hex.Text = "#" + (dialog.Color.ToArgb() & 0xffffff).ToString("X6");
            }
        };
        hex.TextChanged += delegate { if (ValidColor()) swatch.BackColor = ColorTranslator.FromHtml("#" + ColorCode()); };
        hex.BorderStyle = BorderStyle.None;
        hex.AccessibleName = "描边颜色";
        hex.SetBounds(37, 9, 75, 20);
        hex.EnabledChanged += delegate { colorBox.BackColor = hex.BackColor = hex.Enabled ? Color.White : Ui.Bg; };
        colorBox.Controls.AddRange(new Control[] { swatch, hex });
        style.Controls.Add(colorBox);
        usePadding.SetBounds(19, 111, 88, 36);
        style.Controls.Add(usePadding);
        skip.SetBounds(19, 162, 295, 34);
        skip.ForeColor = Ui.Muted;
        style.Controls.Add(skip);

        fixedCanvas.SetBounds(19, 61, 92, 36);
        canvas.Controls.Add(fixedCanvas);
        var wBox = Number(canvas, canvasWidth, "画布宽度");
        var hBox = Number(canvas, canvasHeight, "画布高度");
        var times = Caption(canvas, "×", 0, 61, 24, 36);
        times.TextAlign = ContentAlignment.MiddleCenter;
        times.ForeColor = Ui.Muted;
        var fitLabel = Caption(canvas, "内容适配", 18, 111, 86, 36);
        fit.Items.AddRange(new string[] { "只缩小，不放大", "等比缩放，可放大", "原尺寸居中，超出裁剪" });
        fit.SelectedIndex = 0;
        fit.AccessibleName = "内容适配";
        canvas.Controls.Add(fit);
        hint = Caption(canvas, "", 39, 162, 272, 34);
        hint.ForeColor = Ui.Muted;
        hint.Font = new Font(Font.FontFamily, 9f);
        canvas.Paint += delegate(object s, PaintEventArgs e) {
            Ui.DrawIcon(e.Graphics, "info", Ui.Muted, new Rectangle(20,canvas.Height-39,16,16));
        };
        stroke.CheckedChanged += UpdateMode;
        usePadding.CheckedChanged += UpdateMode;
        fixedCanvas.CheckedChanged += UpdateMode;
        fit.SelectedIndexChanged += UpdateMode;
        outputMode.Items.AddRange(new string[] { "直接导出，重名时询问", "总是新建文件夹", "直接覆盖" });
        outputMode.SelectedIndex = 0;
        outputMode.AccessibleName = "输出方式";
        directory.Controls.Add(outputMode);
        var outputBox = Ui.Field();
        outputBox.Padding = new Padding(11, 9, 10, 5);
        output.BorderStyle = BorderStyle.None;
        output.Dock = DockStyle.Fill;
        output.AccessibleName = "输出目录";
        output.BackColor = Color.White;
        output.ForeColor = Ui.Muted;
        outputBox.Controls.Add(output);
        directory.Controls.Add(outputBox);
        var browse = new Ui.Action { Text = "选择目录" };
        var reset = new Ui.Action { Text = "跟随 PSD", ForeColor = Ui.Purple, Quiet = true };
        directory.Controls.AddRange(new Control[] { browse, reset });
        browse.Click += delegate {
            using (var picker = new FolderBrowserDialog { Description = "选择 PNG 输出目录" }) {
                picker.SelectedPath = GetPickerPath();
                if (picker.ShowDialog(this) == DialogResult.OK) ChooseOutput(picker.SelectedPath);
            }
        };
        reset.Click += delegate { ChooseOutput(""); };
        SetOutput("");
        var trial = new Ui.Action { Name = "TrialExport", Text = "试导出第一张" };
        var all = new Ui.Action { Name = "ExportAll", Text = "导出全部", Icon = "download", Primary = true,
            Font = new Font(Font, FontStyle.Bold) };
        trial.Click += delegate { Run(true); };
        all.Click += delegate { Run(false); };
        status = Caption(fields, "", 1, 0, 365, 24);
        status.ForeColor = Ui.Muted;
        open = new LinkLabel { AutoEllipsis = true, LinkColor = Ui.Purple, UseMnemonic = false,
            LinkBehavior = LinkBehavior.HoverUnderline, TextAlign = ContentAlignment.MiddleLeft };
        open.LinkClicked += delegate { if (Directory.Exists(result)) Process.Start("explorer.exe", "\"" + result + "\""); };
        fields.Controls.AddRange(new Control[] { open, trial, all });
        EventHandler layout = delegate {
            int total = fields.Width, half = (total-14)/2;
            if (total < 660) return;
            int space = Math.Max(0, Math.Min(22, (fields.Height-450)/2));
            int room = half-128;
            style.SetBounds(0,presetBar.Height,half,210+space);
            canvas.SetBounds(half+14,presetBar.Height,total-half-14,210+space);
            widthBox.SetBounds(108,61+space/3,room-124,36);
            colorBox.SetBounds(half-134,61+space/3,114,36);
            padBox.SetBounds(108,111+space*2/3,room,36);
            wBox.SetBounds(108,61+space/3,(room-24)/2,36);
            times.Left = wBox.Right;
            hBox.SetBounds(times.Right,61+space/3,half-times.Right-20,36);
            fit.SetBounds(108,111+space*2/3,room,36);
            stroke.Top = fixedCanvas.Top = times.Top = widthBox.Top;
            fitLabel.Top = padBox.Top;
            skip.Top = hint.Top = 162+space;
            hint.Width = half-50;
            directory.SetBounds(0, style.Bottom+14, total, 114+space/2);
            outputMode.SetBounds(total-227,14,207,36);
            outputBox.SetBounds(20,61+space/3,total-229,36);
            browse.SetBounds(total-199,outputBox.Top,96,36);
            reset.SetBounds(total-98,outputBox.Top,87,36);
            int y = Math.Min(fields.Height-46, directory.Bottom+32);
            trial.SetBounds(total-286,y,132,44);
            all.SetBounds(total-142,y,142,44);
            status.SetBounds(1,y+(open.Visible ? -2 : 10),total-304,24);
            open.SetBounds(1,y+21,total-304,25);
        };
        fields.Resize += layout;
        open.VisibleChanged += layout;
        layout(null, EventArgs.Empty);
        context.FileChanged += ResetOutput;
        ResetOutput(null, EventArgs.Empty);
        // 在读取个人配置前记录界面的出厂参数，避免维护两套初始值。
        defaultPreset = new Preset(DefaultName, CaptureValues());
        LoadPresets(ReadOptions());
        UpdateMode(null, EventArgs.Empty);
    }

    static Label Caption(Control parent, string text, int x, int y, int w, int h)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x,y,w,h), TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true, UseMnemonic = false };
        parent.Controls.Add(label);
        return label;
    }

    Panel Group(string text, string icon)
    {
        var card = Ui.Card();
        card.Paint += delegate(object s, PaintEventArgs e) {
            Ui.DrawIcon(e.Graphics, icon, Ui.Purple, new Rectangle(20,21,20,20));
        };
        var label = Caption(card, text, 46, 12, 128, 38);
        label.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
        if (icon != "folder") {
            label.Width = TextRenderer.MeasureText(text, label.Font).Width;
            var unit = Caption(card, "px", label.Right+3, 14, 32, 36);
            unit.ForeColor = Ui.Muted;
            unit.Font = new Font("Segoe UI", 9f);
        }
        return card;
    }

    static Panel Number(Control parent, NumericUpDown input, string name)
    {
        var box = Ui.Field();
        input.AccessibleName = name + "（像素）";
        input.BorderStyle = BorderStyle.None;

        // Clip the native spinner. The numeric editor still handles validation, typing and arrow keys.
        var editor = new Panel();
        input.TextAlign = HorizontalAlignment.Center;
        input.Font = new Font("Segoe UI", 10f);
        editor.Controls.Add(input);
        var less = new Ui.Action { Name = input.Name + "Decrease", Text = "−", AccessibleName = "减少" + name, Quiet = true, ForeColor = Ui.Muted,
            Font = input.Font, TabStop = false };
        var more = new Ui.Action { Name = input.Name + "Increase", Text = "+", AccessibleName = "增加" + name, Quiet = true, ForeColor = Ui.Muted,
            Font = input.Font, TabStop = false };
        less.Click += delegate { input.DownButton(); };
        more.Click += delegate { input.UpButton(); };
        box.Controls.AddRange(new Control[] { editor, less, more });
        parent.Controls.Add(box);
        box.Resize += delegate {
            int step = Math.Min(32, (box.Width-40)/2);
            less.SetBounds(3,3,step-3,box.Height-6);
            more.SetBounds(box.Width-step,3,step-3,box.Height-6);
            editor.SetBounds(step,8,box.Width-2*step,21);
            input.Width = editor.Width + SystemInformation.VerticalScrollBarWidth;
        };
        input.EnabledChanged += delegate {
            less.Enabled = more.Enabled = input.Enabled;
            box.BackColor = input.BackColor = input.Enabled ? Color.White : Ui.Bg;
        };
        return box;
    }

    // 跟随 PSD 时，实际输出位置和下次手动选目录的起点可以不同。
    string GetPickerPath()
    {
        if (Directory.Exists(lastDirectory)) return lastDirectory;
        if (String.IsNullOrEmpty(context.FilePath)) return "";
        string sourceDir = Path.GetDirectoryName(context.FilePath);
        return Directory.Exists(sourceDir) ? sourceDir : "";
    }

    void ChooseOutput(string value)
    {
        if (value.Length > 0) lastDirectory = value;
        SetOutput(value);
        ResetOutput(null, EventArgs.Empty);
        SaveOptions(true);
    }

    void SetOutput(string value)
    {
        output.Tag = value;
        output.Text = value.Length == 0 ? "与 PSD 源文件同目录" : value;
        output.SelectionStart = output.TextLength;
        output.ScrollToCaret();
    }

    void UpdateMode(object sender, EventArgs args)
    {
        width.Enabled = hex.Enabled = swatch.Enabled = stroke.Checked;
        pad.Enabled = usePadding.Checked;
        canvasWidth.Enabled = canvasHeight.Enabled = fit.Enabled = fixedCanvas.Checked;
        hint.Text = !fixedCanvas.Checked ? "自动裁边，按内容大小加留白" :
            fit.SelectedIndex == 2 ? "原尺寸居中，超出留白范围的部分会裁掉" : "等比缩放，居中并保留四周留白";
    }

    void ResetOutput(object sender, EventArgs args)
    {
        open.Visible = false;
        status.Text = String.IsNullOrEmpty(context.FilePath) ? "请先选择 PSD 文件。" : "试导出会使用最上方的可见物品层。";
    }

    string ColorCode() { return hex.Text.Trim().TrimStart('#').ToUpperInvariant(); }
    bool ValidColor() { return Regex.IsMatch(ColorCode(), @"\A[0-9A-F]{6}\z"); }

    string ReadOptions()
    {
        if (!File.Exists(settings)) return null;
        try {
            var saved = File.ReadAllLines(settings);
            if (saved.Length < 4) return null;
            var values = CaptureValues();
            Array.Copy(saved, values, saved.Length >= 10 ? 9 : 4);
            values[9] = saved.Length > 10 ? saved[10] : "0";
            values[10] = saved.Length > 13 ? saved[13] : "1";
            if (saved.Length >= 10) {
                SetOutput(saved[9]);
                lastDirectory = saved.Length > 11 ? saved[11] : saved[9];
            }
            if (!ValidValues(values)) { status.Text = "配置参数无效，已使用默认设置。"; return null; }
            ApplyValues(values);
            return saved.Length > 12 ? saved[12] : null;
        } catch (IOException) { status.Text = "配置文件不可读，已使用默认设置。"; }
        catch (UnauthorizedAccessException) { status.Text = "没有权限读取配置，已使用默认设置。"; }
        return null;
    }

    void SaveOptions(bool directoryOnly)
    {
        try {
            string[] values = null;
            if (directoryOnly && File.Exists(settings)) {
                values = File.ReadAllLines(settings);
                if (values.Length >= 10) {
                    int oldLength = values.Length;
                    if (oldLength < 14) Array.Resize(ref values, 14);
                    if (oldLength < 11) values[10] = "0";
                    if (oldLength < 14) values[13] = "1";
                } else values = null;
            }
            if (values == null) {
                values = CaptureValues();
                Array.Resize(ref values, 14);
                if (!ValidColor()) values[1] = "000000";
                values[13] = values[10];
                values[10] = values[9];
                values[12] = active == defaultPreset ? "" : active.Name;
            }
            values[9] = (string)output.Tag;
            values[11] = lastDirectory;
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllLines(settings, values);
        } catch (IOException) { status.Text = "未能保存设置，本次选择仍然有效。"; }
        catch (UnauthorizedAccessException) { status.Text = "没有权限保存设置，本次选择仍然有效。"; }
    }

    int ConfirmExport(string directory, string[] names)
    {
        if (InvokeRequired)
            return (int)Invoke(new Func<string, string[], int>(ConfirmExport), directory, names);

        using (var dialog = new Form {
            Name = "ExportConflict", Text = "发现同名 PNG", Font = Font,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(528, 348), MaximizeBox = false, MinimizeBox = false,
            ShowInTaskbar = false, BackColor = Color.White, ForeColor = ForeColor,
            AutoScaleMode = AutoScaleMode.Dpi
        }) {
            var prompt = new Label { Bounds = new Rectangle(18, 15, 492, 28), Font = new Font(Font, FontStyle.Bold),
                Text = "输出目录中已有 " + names.Length + " 张同名图片，请选择本次导出方式。" };
            var path = new TextBox { Bounds = new Rectangle(20, 48, 488, 25), ReadOnly = true,
                Text = directory, BackColor = Ui.Bg, ForeColor = Ui.Muted, BorderStyle = BorderStyle.None, TabStop = false };
            var conflicts = new ListBox { Name = "Conflicts", Bounds = new Rectangle(20, 85, 488, 146),
                HorizontalScrollbar = true, IntegralHeight = false, TabStop = false, BorderStyle = BorderStyle.FixedSingle };
            conflicts.Items.AddRange(names);
            var note = new Label { Bounds = new Rectangle(18, 241, 492, 44),
                ForeColor = Ui.Muted, Text = "覆盖仅替换上列图片。新建文件夹会保留原文件，取消则不写入。" };
            var overwrite = new Ui.Action { Name = "Overwrite", Text = "覆盖同名文件", Bounds = new Rectangle(20,292,152,36),
                DialogResult = DialogResult.Yes, ForeColor = Color.Firebrick, TabIndex = 2 };
            var folder = new Ui.Action { Name = "NewFolder", Text = "新建文件夹", Bounds = new Rectangle(188,292,152,36),
                DialogResult = DialogResult.No, TabIndex = 1 };
            var cancel = new Ui.Action { Name = "CancelExport", Text = "取消", Bounds = new Rectangle(356,292,152,36),
                DialogResult = DialogResult.Cancel, TabIndex = 0 };
            dialog.Controls.AddRange(new Control[] { prompt, path, conflicts, note, overwrite, folder, cancel });
            dialog.AcceptButton = cancel;
            dialog.CancelButton = cancel;
            dialog.ActiveControl = cancel;
            switch (dialog.ShowDialog(FindForm())) {
                case DialogResult.Yes: return FastExport.Overwrite;
                case DialogResult.No: return FastExport.NewFolder;
                default: return 0;
            }
        }
    }

    async void Run(bool first)
    {
        if (context.Busy) return;
        var source = context.FilePath;
        if (!File.Exists(source)) { status.Text = "请先选择有效的 PSD 文件。"; return; }
        if (stroke.Checked && !ValidColor()) { status.Text = "请填写六位颜色值，例如 #2463EB。"; hex.Focus(); return; }
        int w = (int)width.Value, p = usePadding.Checked ? (int)pad.Value : 0;
        bool background = skip.Checked;
        bool outlined = stroke.Checked, fixedSize = fixedCanvas.Checked;
        string rgb = ValidColor() ? ColorCode() : "000000";
        int cw = (int)canvasWidth.Value, ch = (int)canvasHeight.Value, mode = fit.SelectedIndex;
        string target = (string)output.Tag;
        bool createFolder = outputMode.SelectedIndex == 1;
        bool directOverwrite = outputMode.SelectedIndex == 2;
        Func<string, string[], int> confirm = ConfirmExport;
        if (directOverwrite) confirm = delegate(string directory, string[] names) { return FastExport.Overwrite; };
        if (fixedSize && (cw <= 2*p || ch <= 2*p)) {
            status.Text = "画布宽高都必须大于两倍透明留白，请调大画布或减少留白。";
            pad.Focus();
            return;
        }
        if (target.Length > 0 && !Directory.Exists(target)) {
            status.Text = "输出目录不存在，请重新选择或点击「跟随 PSD」。";
            return;
        }
        context.SetBusy(true);
        fields.Enabled = false;
        open.Visible = false;
        try {
            IProgress<string> progress = new Progress<string>(s => status.Text = s);
            result = await Task.Run(() => FastExport.Export(source, outlined ? w : 0, rgb, p, first, background, progress.Report,
                fixedSize ? cw : 0, fixedSize ? ch : 0, mode, target.Length == 0 ? null : target, createFolder, confirm));
            if (result == null) { status.Text = "已取消导出，未写入图片。"; return; }
            open.Text = "打开输出文件夹    " + Path.GetFileName(result);
            open.Visible = true;
            SaveOptions(false);
        } catch (Exception ex) {
            status.Text = "导出未完成";
            MessageBox.Show(this, ex.GetBaseException().Message, "导出未完成", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        } finally {
            fields.Enabled = true;
            context.SetBusy(false);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) context.FileChanged -= ResetOutput;
        base.Dispose(disposing);
    }
}
