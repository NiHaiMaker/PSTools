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
    readonly Label status;
    readonly LinkLabel open;
    readonly Button swatch;
    readonly Panel fields;
    string result;
    static readonly Color Blue = Color.FromArgb(37, 99, 235);
    static readonly Color Muted = Color.FromArgb(88, 104, 126);

    public ExportPanel(ToolContext context)
    {
        this.context = context;
        settings = Path.Combine(context.DataRoot, "PsdItemExport", "options.txt");
        BackColor = Color.White;
        Size = new Size(698, 405);
        Font = new Font("Microsoft YaHei UI", 9.5f);
        fields = new Panel { Dock = DockStyle.Top, Height = 268 };
        Controls.Add(fields);
        fields.Controls.Add(new Label { Left = 2, Top = 0, Height = 1, Width = 693,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.FromArgb(227,232,240) });
        LabelAt("外描边宽度（px）", 0, 22);
        LabelAt("描边颜色", 203, 22);
        LabelAt("透明留白（px）", 431, 22);
        width.SetBounds(3, 53, 172, 30);
        hex.SetBounds(250, 53, 153, 30);
        pad.SetBounds(434, 53, 172, 30);
        fields.Controls.AddRange(new Control[] { width, hex, pad });
        swatch = new Button { Left = 206, Top = 53, Width = 36, Height = hex.Height, FlatStyle = FlatStyle.Flat,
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
        skip.Location = new Point(3, 104);
        fields.Controls.Add(skip);
        var hint = LabelAt("仅处理可见图层，忽略原有样式。每次在 PSD 旁新建文件夹，同名图片自动编号。", 0, 137);
        hint.Width = 640;
        hint.ForeColor = Muted;
        var trial = ActionButton("试导出第一张", 3, false);
        var all = ActionButton("导出全部", 187, true);
        trial.Click += delegate { Run(true); };
        all.Click += delegate { Run(false); };
        status = new Label { Bounds = new Rectangle(2, 280, 672, 42), ForeColor = Muted, AutoEllipsis = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false };
        open = new LinkLabel { Bounds = new Rectangle(2, 326, 660, 32), AutoEllipsis = true, LinkColor = Blue,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false };
        open.LinkClicked += delegate { if (Directory.Exists(result)) Process.Start("explorer.exe", "\"" + result + "\""); };
        Controls.AddRange(new Control[] { status, open });
        context.FileChanged += ResetOutput;
        ResetOutput(null, EventArgs.Empty);
        ReadOptions();
    }

    Label LabelAt(string text, int x, int y)
    {
        var label = new Label { Text = text, Bounds = new Rectangle(x, y, 185, 27) };
        fields.Controls.Add(label);
        return label;
    }

    Button ActionButton(string text, int x, bool primary)
    {
        var button = new Button { Text = text, Left = x, Top = 196, Width = 170, Height = 43,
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
            if (saved.Length == 4 && int.TryParse(saved[0], out w) && int.TryParse(saved[2], out p) &&
                w >= 1 && w <= 64 && p >= 0 && p <= 128 && Regex.IsMatch(saved[1], @"\A[0-9A-F]{6}\z")) {
                width.Value = w; hex.Text = "#" + saved[1]; pad.Value = p; skip.Checked = saved[3] == "1";
            }
        } catch (IOException) { status.Text = "配置文件不可读，已使用默认设置。"; }
        catch (UnauthorizedAccessException) { status.Text = "没有权限读取配置，已使用默认设置。"; }
    }

    async void Run(bool first)
    {
        if (context.Busy) return;
        var source = context.FilePath;
        if (!File.Exists(source)) { status.Text = "请先选择有效的 PSD 文件。"; return; }
        if (!ValidColor()) { status.Text = "请填写六位颜色值，例如 #2463EB。"; hex.Focus(); return; }
        int w = (int)width.Value, p = (int)pad.Value;
        bool background = skip.Checked;
        string rgb = ColorCode();
        context.SetBusy(true);
        fields.Enabled = false;
        open.Visible = false;
        try {
            var progress = new Progress<string>(s => status.Text = s) as IProgress<string>;
            result = await Task.Run(() => FastExport.Export(source, w, rgb, p, first, background, progress.Report));
            open.Text = "打开输出文件夹    " + Path.GetFileName(result);
            open.Visible = true;
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                File.WriteAllLines(settings, new[] { w.ToString(), rgb, p.ToString(), background ? "1" : "0" });
            } catch (IOException) { status.Text += "    未能保存参数。"; }
            catch (UnauthorizedAccessException) { status.Text += "    未能保存参数。"; }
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
