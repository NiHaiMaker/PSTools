using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed class ToolContext
{
    public string FilePath { get; private set; }
    public event EventHandler FileChanged;
    public event EventHandler BusyChanged;
    public bool Busy { get; private set; }
    public readonly string DataRoot;
    public static readonly string DefaultRoot = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "PSTools");

    public ToolContext(string path, string dataRoot) { DataRoot = dataRoot; FilePath = path ?? ""; }

    internal void SelectFile(string path)
    {
        if (Busy) return;
        FilePath = path;
        if (FileChanged != null) FileChanged(this, EventArgs.Empty);
    }

    public void SetBusy(bool value)
    {
        Busy = value;
        if (BusyChanged != null) BusyChanged(this, EventArgs.Empty);
    }
}

internal sealed class ToolSpec
{
    public readonly string Id, Title, Version, Description;
    public readonly Func<ToolContext, UserControl> Create;

    public ToolSpec(string id, string title, string version, string description, Func<ToolContext, UserControl> create)
    {
        Id = id; Title = title; Version = version; Description = description; Create = create;
    }
}

internal sealed class ToolsWindow : Form
{
    readonly ToolContext context;
    readonly Dictionary<ToolSpec, Ui.Action> buttons = new Dictionary<ToolSpec, Ui.Action>();
    readonly Dictionary<ToolSpec, UserControl> panels = new Dictionary<ToolSpec, UserControl>();
    readonly Panel workspace = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg };
    readonly Label heading, description, version, fileName;
    readonly TextBox path;
    readonly Button choose, help, versionLog;
    ToolSpec currentTool;
    readonly string recent;

    Label Caption(Control parent, string text, int x, int y, int width, int height, float size, Color color, bool bold = false)
    {
        var label = new Label {
            Text = text, ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            Bounds = new Rectangle(x, y, width, height), UseMnemonic = false,
            Font = new Font(Font.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular)
        };
        parent.Controls.Add(label);
        return label;
    }

    internal ToolsWindow(string initial, string dataRoot)
    {
        recent = Path.Combine(dataRoot, "recent.txt");
        SuspendLayout();
        Text = "PSTools";
        Name = "PSTools";
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ForeColor = Ui.Ink;
        BackColor = Ui.Bg;
        var executable = typeof(ToolsWindow).Assembly.Location;
        if (executable.Length > 0) Icon = Icon.ExtractAssociatedIcon(executable);
        ClientSize = new Size(1020, 696);
        MinimumSize = new Size(944, 684);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AllowDrop = true;
        if (initial == null && File.Exists(recent)) {
            try { initial = File.ReadAllText(recent); } catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        context = new ToolContext(IsPsd(initial) ? Path.GetFullPath(initial) : "", dataRoot);
        var nav = new Panel { Dock = DockStyle.Left, Size = new Size(204, 650), BackColor = Color.White };
        var main = new Panel { Dock = DockStyle.Fill, Size = new Size(816,650), Padding = new Padding(26, 0, 26, 22) };
        main.Resize += delegate {
            int inset = Math.Max(26, (main.Width - 1060)/2);
            main.Padding = new Padding(inset,0,inset,22);
        };
        Controls.Add(main);
        Controls.Add(nav);
        nav.Paint += delegate(object sender, PaintEventArgs e) {
            var g = e.Graphics;
            using (var p = new Pen(Ui.Line)) {
                g.DrawLine(p, nav.Width-1, 0, nav.Width-1, nav.Height);
                g.DrawLine(p, 20, nav.Height-110, nav.Width-20, nav.Height-110);
            }
            if (Icon != null) g.DrawIcon(Icon, new Rectangle(22, 26, 34, 34));
            Ui.Round(g, new Rectangle(31, nav.Height-35, 9, 9), 4, Color.FromArgb(30,179,130), Color.Transparent);
        };
        nav.Resize += delegate { nav.Invalidate(); };
        var brand = Caption(nav, "PSTools", 63, 21, 133, 42, 16, Ui.Ink, true);
        brand.Font = new Font("Segoe UI", 17, FontStyle.Bold);
        Caption(nav, "工具箱", 24, 91, 142, 24, 9, Ui.Muted, true);
        var footer = Caption(nav, "本地处理", 48, 605, 135, 30, 9, Ui.Muted);
        footer.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        help = new Ui.Action {
            Name = "ToolHelp", Text = "使用说明", Bounds = new Rectangle(14, 552, 174, 44),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom, Navigation = true, Icon = "help", ForeColor = Ui.Muted
        };
        help.Click += delegate { ShowToolHelp(currentTool); };
        nav.Controls.Add(help);
        versionLog = new Ui.Action {
            Name = "VersionLog", Text = "版本日志", Bounds = new Rectangle(14, 504, 174, 44),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom, Navigation = true, Icon = "info", ForeColor = Ui.Muted
        };
        versionLog.Click += delegate { ShowVersionLog(); };
        nav.Controls.Add(versionLog);

        var top = new Panel { Dock = DockStyle.Top, Size = new Size(764, 179) };
        main.Controls.Add(workspace);
        main.Controls.Add(top);
        heading = Caption(top, "", 0, 17, 460, 38, 17, Ui.Ink, true);
        description = Caption(top, "", 1, 54, 762, 24, 9.5f, Ui.Muted);
        description.Anchor |= AnchorStyles.Right;
        version = Caption(top, "", 628, 24, 132, 26, 9, Ui.Muted);
        version.TextAlign = ContentAlignment.MiddleRight;
        version.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        var file = Ui.Card();
        file.SetBounds(0, 93, 764, 72);
        file.Anchor |= AnchorStyles.Right;
        file.Paint += delegate(object sender, PaintEventArgs e) {
            Ui.Round(e.Graphics, new Rectangle(17, 15, 42, 42), 10, Ui.Tint, Color.Transparent);
            Ui.DrawIcon(e.Graphics, "image", Ui.Purple, new Rectangle(26, 24, 24, 24));
        };
        top.Controls.Add(file);
        fileName = Caption(file, "", 71, 11, 538, 25, 10, Ui.Ink, true);
        fileName.Anchor |= AnchorStyles.Right;
        path = new TextBox { Name = "SourcePath", ReadOnly = true, AllowDrop = true, BorderStyle = BorderStyle.None,
            BackColor = Color.White, ForeColor = Ui.Muted, Dock = DockStyle.Fill, TabStop = false,
            Font = new Font(Font.FontFamily,9f) };
        var pathBox = new Panel { Bounds = new Rectangle(74, 38, 535, 23), BackColor = path.BackColor };
        pathBox.Anchor |= AnchorStyles.Right;
        pathBox.Controls.Add(path);
        file.Controls.Add(pathBox);
        choose = new Ui.Action { Name = "ChooseFile", Text = "选择 PSD", Icon = "folder", Bounds = new Rectangle(629,17,116,38),
            ForeColor = Ui.Purple, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        file.Controls.Add(choose);
        choose.Click += delegate {
            string sourceDirectory = GetSourcePickerDirectory();
            using (var dialog = new OpenFileDialog {
                Filter = "PSD 文档|*.psd", CheckFileExists = true,
                InitialDirectory = sourceDirectory,
                FileName = IsPsd(context.FilePath) ? Path.GetFileName(context.FilePath) : ""
            }) {
                if (dialog.ShowDialog(this) == DialogResult.OK) context.SelectFile(dialog.FileName);
            }
        };
        context.FileChanged += delegate { DisplayPath(); };
        context.BusyChanged += delegate { choose.Enabled = !context.Busy; nav.Enabled = !context.Busy; };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (context.Busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        };
        DragEnter += OnDragFile;
        path.DragEnter += OnDragFile;
        DragDrop += OnDropFile;
        path.DragDrop += OnDropFile;
        var list = new FlowLayoutPanel {
            Bounds = new Rectangle(0, 122, nav.Width-1, versionLog.Top - 140), WrapContents = false, AutoScroll = true,
            FlowDirection = FlowDirection.TopDown, Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom
        };
        nav.Controls.Add(list);
        foreach (var item in Catalog.All) {
            ToolSpec spec = item;
            var button = new Ui.Action {
                Name = spec.Id, Text = spec.Title, Width = 174, Height = 46,
                Margin = new Padding(14, 1, 0, 5), Navigation = true,
                Icon = spec.Id == "PsdItemExport" ? "export" : spec.Id == "LayerPreview" ? "layers" : "image",
                Font = new Font(Font.FontFamily, 10f)
            };
            button.Click += delegate { ShowTool(spec); };
            list.Controls.Add(button);
            buttons.Add(spec, button);
        }
        ResumeLayout(true);
        DisplayPath();
        ShowTool(Catalog.All[0]);
    }

    static bool IsPsd(string file)
    {
        return File.Exists(file) && file.EndsWith(".psd", StringComparison.OrdinalIgnoreCase);
    }

    string GetSourcePickerDirectory()
    {
        if (String.IsNullOrEmpty(context.FilePath)) return "";
        string currentDirectory = Path.GetDirectoryName(context.FilePath);
        return Directory.Exists(currentDirectory) ? currentDirectory : "";
    }

    void DisplayPath()
    {
        fileName.Text = context.FilePath == "" ? "选择源文件" : Path.GetFileName(context.FilePath);
        path.Text = context.FilePath == "" ? "将 PSD 文件拖到这里，或点击右侧按钮选择" : context.FilePath;
        path.SelectionStart = path.TextLength;
        path.ScrollToCaret();
        if (context.FilePath == "") return;
        try {
            Directory.CreateDirectory(context.DataRoot);
            File.WriteAllText(recent, context.FilePath);
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    void ShowTool(ToolSpec spec)
    {
        if (context.Busy) return;
        UserControl pane;
        if (!panels.TryGetValue(spec, out pane)) {
            pane = spec.Create(context);
            pane.Dock = DockStyle.Fill;
            panels.Add(spec, pane);
            workspace.Controls.Add(pane);
        }
        foreach (var pair in panels) pair.Value.Visible = pair.Key == spec;
        foreach (var pair in buttons) {
            pair.Value.Selected = pair.Key == spec;
            pair.Value.Invalidate();
        }
        currentTool = spec;
        help.AccessibleName = spec.Title + "使用说明";
        heading.Text = spec.Title;
        version.Text = "v" + spec.Version;
        description.Text = spec.Description;
        pane.BringToFront();
    }

    internal static string ReadHelp(string id)
    {
        using (var stream = typeof(ToolsWindow).Assembly.GetManifestResourceStream(id + "-Windows/使用说明.txt")) {
            if (stream == null) return "当前版本未包含此工具的使用说明。";
            using (var reader = new StreamReader(stream, System.Text.Encoding.UTF8))
                return reader.ReadToEnd();
        }
    }

    void ShowToolHelp(ToolSpec spec)
    {
        using (var dialog = new Form {
            Text = spec.Title + " · 使用说明", Font = Font, BackColor = Color.White,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
            ClientSize = new Size(640, 460), MinimumSize = new Size(400, 280),
            AutoScaleMode = AutoScaleMode.Dpi, Padding = new Padding(20)
        }) {
            var text = new RichTextBox {
                Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ReadOnly = true,
                BackColor = Color.White, ForeColor = Ui.Ink, DetectUrls = false, Text = ReadHelp(spec.Id)
            };
            var bottom = new FlowLayoutPanel {
                Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft
            };
            var close = new Ui.Action { Text = "关闭", Primary = true, Size = new Size(88, 34), DialogResult = DialogResult.Cancel };
            bottom.Controls.Add(close);
            dialog.Controls.Add(text);
            dialog.Controls.Add(bottom);
            dialog.CancelButton = close;
            dialog.ShowDialog(this);
        }
    }

    void ShowVersionLog()
    {
        using (var dialog = new Form {
            Name = "VersionLogDialog", Text = "PSTools · 版本日志", Font = Font,
            BackColor = Color.White, ForeColor = Ui.Ink, StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false, ClientSize = new Size(640, 500), MinimumSize = new Size(440, 340),
            AutoScaleMode = AutoScaleMode.Dpi, Padding = new Padding(20)
        }) {
            var header = new Panel { Dock = DockStyle.Top, Height = 54 };
            var title = Caption(header, "版本日志", 0, 0, 360, 30, 16, Ui.Ink, true);
            var current = Caption(header, "当前版本 v" + AppInfo.Version, 0, 30, 360, 22, 9, Ui.Muted);
            dialog.Controls.Add(header);
            var text = new RichTextBox {
                Name = "ReleaseNotes", Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
                ReadOnly = true, BackColor = Color.White, ForeColor = Ui.Ink,
                DetectUrls = true, Text = AppInfo.ReleaseNotes, ScrollBars = RichTextBoxScrollBars.Vertical
            };
            var bottom = new FlowLayoutPanel {
                Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            var check = new Ui.Action { Name = "CheckUpdate", Text = "检查更新", Size = new Size(110, 36), Icon = "download" };
            var release = new Ui.Action { Name = "OpenReleases", Text = "打开发布页", Size = new Size(112, 36), Quiet = true };
            var close = new Ui.Action { Name = "CloseVersionLog", Text = "关闭", Size = new Size(88, 36), Primary = true,
                DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
            release.Click += delegate {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppInfo.ReleasesUrl) { UseShellExecute = true });
            };
            check.Click += async delegate {
                check.Enabled = false;
                try { await UpdateService.CheckAsync(dialog, true); }
                finally { check.Enabled = true; }
            };
            bottom.Controls.Add(check);
            bottom.Controls.Add(release);
            bottom.Controls.Add(close);
            dialog.Controls.Add(text);
            dialog.Controls.Add(bottom);
            dialog.CancelButton = close;
            dialog.ShowDialog(this);
        }
    }

    string Dropped(DragEventArgs e)
    {
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        return !context.Busy && files != null && files.Length == 1 && IsPsd(files[0]) ? files[0] : null;
    }
    void OnDragFile(object sender, DragEventArgs e) { e.Effect = Dropped(e) == null ? DragDropEffects.None : DragDropEffects.Copy; }
    void OnDropFile(object sender, DragEventArgs e) { var file = Dropped(e); if (file != null) context.SelectFile(file); }

    [STAThread] static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var window = new ToolsWindow(args.FirstOrDefault(), ToolContext.DefaultRoot);
        window.Shown += async delegate { await UpdateService.CheckAsync(window, false); };
        Application.Run(window);
    }
}
