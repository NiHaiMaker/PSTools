using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed class ExportPanel : UserControl
{
    readonly ToolContext context;
    readonly string settings;
    readonly NumericUpDown width = new NumericUpDown { Minimum = 1, Maximum = 64, Value = 2, Name = "StrokeWidth" };
    readonly NumericUpDown pad = new NumericUpDown { Minimum = 0, Maximum = 128, Value = 2, Name = "PaddingWidth" };
    readonly TextBox hex = new TextBox { Text = "#000000", MaxLength = 7, Name = "StrokeColor" };
    readonly CheckBox skip = new CheckBox { Text = "跳过铺满画布的完全不透明底层", Checked = true, AutoSize = true };
    readonly CheckBox stroke = new CheckBox { Name = "UseStroke", Text = "外描边（px）", Checked = true, AutoSize = true };
    readonly CheckBox fixedCanvas = new CheckBox { Name = "UseCanvas", Text = "固定画布", AutoSize = true };
    readonly NumericUpDown canvasWidth = new NumericUpDown { Minimum = 1, Maximum = 8192, Value = 512, Name = "CanvasWidth" };
    readonly NumericUpDown canvasHeight = new NumericUpDown { Minimum = 1, Maximum = 8192, Value = 512, Name = "CanvasHeight" };
    readonly ComboBox fit = new ComboBox { Name = "CanvasFit", DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox outputMode = new ComboBox { Name = "OutputMode", DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox output = new TextBox { Name = "OutputRoot", ReadOnly = true };
    readonly Label hint;
    readonly Label status;
    readonly LinkLabel open;
    readonly Button swatch;
    readonly Panel fields;
    string result;
    string lastDirectory = "";
    static readonly Color Blue = Color.FromArgb(37, 99, 235);
    static readonly Color Muted = Color.FromArgb(88, 104, 126);

    public ExportPanel(ToolContext context)
    {
        this.context = context;
        settings = Path.Combine(context.DataRoot, "PsdItemExport", "options.txt");
        BackColor = Color.White;
        Size = new Size(698, 405);
        Font = new Font("Microsoft YaHei UI", 9.5f);
        fields = new Panel { Dock = DockStyle.Top, Height = 324 };
        Controls.Add(fields);
        fields.Controls.Add(new Label { Left = 2, Top = 0, Height = 1, Width = 693,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.FromArgb(227,232,240) });
        stroke.Location = new Point(3, 12);
        fields.Controls.Add(stroke);
        LabelAt("描边颜色", 203, 12);
        LabelAt("透明留白（px）", 431, 12);
        width.SetBounds(3, 41, 172, 30);
        hex.SetBounds(250, 41, 153, 30);
        pad.SetBounds(434, 41, 212, 30);
        fields.Controls.AddRange(new Control[] { width, hex, pad });
        swatch = new Button { Left = 206, Top = 41, Width = 36, Height = hex.Height, FlatStyle = FlatStyle.Flat,
            BackColor = Color.Black, Cursor = Cursors.Hand, AccessibleName = "选择描边颜色" };
        swatch.FlatAppearance.BorderColor = Color.Silver;
        swatch.Click += delegate {
            using (var dialog = new ColorDialog { FullOpen = true, Color = swatch.BackColor }) {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    hex.Text = "#" + (dialog.Color.ToArgb() & 0xffffff).ToString("X6");
            }
        };
        hex.TextChanged += delegate { if (ValidColor()) swatch.BackColor = ColorTranslator.FromHtml("#" + ColorCode()); };
        fields.Controls.Add(swatch);
        fixedCanvas.Location = new Point(3, 83);
        LabelAt("宽 × 高（px）", 130, 83).ForeColor = Muted;
        LabelAt("内容适配", 347, 83);
        canvasWidth.SetBounds(3, 112, 145, 26);
        LabelAt("×", 158, 113).Width = 24;
        canvasHeight.SetBounds(182, 112, 145, 26);
        fit.Items.AddRange(new string[] { "只缩小，不放大", "等比缩放，可放大", "原尺寸居中，超出裁剪" });
        fit.SelectedIndex = 0;
        fit.SetBounds(350, 111, 296, 26);
        skip.Location = new Point(3, 155);
        hint = LabelAt("", 270, 156);
        hint.Width = 378;
        hint.ForeColor = Muted;
        fields.Controls.AddRange(new Control[] { fixedCanvas, canvasWidth, canvasHeight, fit, skip });
        stroke.CheckedChanged += UpdateMode;
        fixedCanvas.CheckedChanged += UpdateMode;
        fit.SelectedIndexChanged += UpdateMode;
        LabelAt("输出目录", 0, 195);
        outputMode.Items.AddRange(new string[] { "直接导出，重名时询问", "总是新建文件夹" });
        outputMode.SelectedIndex = 0;
        outputMode.SetBounds(95, 190, 234, 26);
        fields.Controls.Add(outputMode);
        output.SetBounds(3, 224, 428, 28);
        output.BackColor = Color.FromArgb(243,246,250);
        output.ForeColor = Muted;
        fields.Controls.Add(output);
        var browse = ActionButton("选择目录…", 444, false);
        browse.SetBounds(444, 221, 100, 31);
        var reset = ActionButton("跟随 PSD", 552, false);
        reset.SetBounds(552, 221, 94, 31);
        browse.Click += delegate {
            using (var picker = new FolderBrowserDialog { Description = "选择 PNG 输出目录" }) {
                picker.SelectedPath = GetPickerPath();
                if (picker.ShowDialog(this) == DialogResult.OK) ChooseOutput(picker.SelectedPath);
            }
        };
        reset.Click += delegate { ChooseOutput(""); };
        SetOutput("");
        var trial = ActionButton("试导出第一张", 3, false);
        var all = ActionButton("导出全部", 187, true);
        trial.Click += delegate { Run(true); };
        all.Click += delegate { Run(false); };
        status = new Label { Bounds = new Rectangle(2, 329, 672, 28), ForeColor = Muted, AutoEllipsis = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false };
        open = new LinkLabel { Bounds = new Rectangle(2, 360, 660, 32), AutoEllipsis = true, LinkColor = Blue,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false };
        open.LinkClicked += delegate { if (Directory.Exists(result)) Process.Start("explorer.exe", "\"" + result + "\""); };
        Controls.AddRange(new Control[] { status, open });
        context.FileChanged += ResetOutput;
        ResetOutput(null, EventArgs.Empty);
        ReadOptions();
        UpdateMode(null, EventArgs.Empty);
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
        canvasWidth.Enabled = canvasHeight.Enabled = fit.Enabled = fixedCanvas.Checked;
        hint.Text = !fixedCanvas.Checked ? "自动裁边，按内容大小加留白" :
            fit.SelectedIndex == 2 ? "原尺寸居中，超出留白内框的部分会被裁掉" : "含描边等比适配，居中并保留四周留白";
    }

    Label LabelAt(string text, int x, int y)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x, y, 185, 27) };
        fields.Controls.Add(label);
        return label;
    }

    Button ActionButton(string text, int x, bool primary)
    {
        var button = new Button { Text = text, Left = x, Top = 269, Width = 170, Height = 43,
            FlatStyle = FlatStyle.Flat, BackColor = primary ? Blue : Color.White,
            ForeColor = primary ? Color.White : Blue, Cursor = Cursors.Hand };
        button.FlatAppearance.BorderColor = primary ? Blue : Color.FromArgb(187,204,228);
        fields.Controls.Add(button);
        return button;
    }

    void ResetOutput(object sender, EventArgs args)
    {
        open.Visible = false;
        status.Text = String.IsNullOrEmpty(context.FilePath) ? "请先选择 PSD 文件。" : "试导出会使用最上方的可见物品层。";
    }

    string ColorCode() { return hex.Text.Trim().TrimStart('#').ToUpperInvariant(); }
    bool ValidColor() { return Regex.IsMatch(ColorCode(), @"\A[0-9A-F]{6}\z"); }

    void ReadOptions()
    {
        if (!File.Exists(settings)) return;
        try {
            var saved = File.ReadAllLines(settings);
            int w, p;
            if (saved.Length >= 4 && int.TryParse(saved[0], out w) && int.TryParse(saved[2], out p) &&
                w >= 1 && w <= 64 && p >= 0 && p <= 128 && Regex.IsMatch(saved[1], @"\A[0-9A-F]{6}\z")) {
                width.Value = w; hex.Text = "#" + saved[1]; pad.Value = p; skip.Checked = saved[3] == "1";
                int cw, ch, mode;
                if (saved.Length >= 10 && int.TryParse(saved[6], out cw) && int.TryParse(saved[7], out ch) &&
                    int.TryParse(saved[8], out mode) && cw > 0 && cw <= 8192 && ch > 0 && ch <= 8192 &&
                    mode >= 0 && mode < fit.Items.Count) {
                    stroke.Checked = saved[4] == "1";
                    fixedCanvas.Checked = saved[5] == "1";
                    canvasWidth.Value = cw; canvasHeight.Value = ch; fit.SelectedIndex = mode;
                    SetOutput(saved[9]);
                    lastDirectory = saved.Length > 11 ? saved[11] : saved[9];
                    outputMode.SelectedIndex = saved.Length > 10 && saved[10] == "1" ? 1 : 0;
                }
            }
        } catch (IOException) { status.Text = "配置文件不可读，已使用默认设置。"; }
        catch (UnauthorizedAccessException) { status.Text = "没有权限读取配置，已使用默认设置。"; }
    }

    void SaveOptions(bool directoryOnly)
    {
        try {
            string[] values = null;
            if (directoryOnly && File.Exists(settings)) {
                values = File.ReadAllLines(settings);
                if (values.Length >= 10) {
                    int oldLength = values.Length;
                    if (oldLength < 12) Array.Resize(ref values, 12);
                    if (oldLength < 11) values[10] = "0";
                } else values = null;
            }
            if (values == null) {
                values = new[] { width.Value.ToString(), ValidColor() ? ColorCode() : "000000",
                    pad.Value.ToString(), skip.Checked ? "1" : "0", stroke.Checked ? "1" : "0",
                    fixedCanvas.Checked ? "1" : "0", canvasWidth.Value.ToString(), canvasHeight.Value.ToString(),
                    fit.SelectedIndex.ToString(), "", outputMode.SelectedIndex == 1 ? "1" : "0", "" };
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
            var prompt = new Label { Bounds = new Rectangle(18, 15, 492, 28),
                Text = "输出目录中已有 " + names.Length + " 张同名图片，请选择本次导出方式。" };
            var path = new TextBox { Bounds = new Rectangle(20, 48, 488, 25), ReadOnly = true,
                Text = directory, TabStop = false };
            var conflicts = new ListBox { Name = "Conflicts", Bounds = new Rectangle(20, 85, 488, 146),
                HorizontalScrollbar = true, IntegralHeight = false, TabStop = false };
            conflicts.Items.AddRange(names);
            var note = new Label { Bounds = new Rectangle(18, 241, 492, 44),
                Text = "覆盖仅替换上列图片。新建文件夹会保留原文件，取消则不写入。" };
            var overwrite = new Button { Name = "Overwrite", Text = "覆盖同名文件", Bounds = new Rectangle(20,292,152,36),
                DialogResult = DialogResult.Yes, ForeColor = Color.Firebrick, TabIndex = 2 };
            var folder = new Button { Name = "NewFolder", Text = "新建文件夹", Bounds = new Rectangle(188,292,152,36),
                DialogResult = DialogResult.No, TabIndex = 1 };
            var cancel = new Button { Name = "CancelExport", Text = "取消", Bounds = new Rectangle(356,292,152,36),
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
        int w = (int)width.Value, p = (int)pad.Value;
        bool background = skip.Checked;
        bool outlined = stroke.Checked, fixedSize = fixedCanvas.Checked;
        string rgb = ValidColor() ? ColorCode() : "000000";
        int cw = (int)canvasWidth.Value, ch = (int)canvasHeight.Value, mode = fit.SelectedIndex;
        string target = (string)output.Tag;
        bool createFolder = outputMode.SelectedIndex == 1;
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
                fixedSize ? cw : 0, fixedSize ? ch : 0, mode, target.Length == 0 ? null : target, createFolder, ConfirmExport));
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
