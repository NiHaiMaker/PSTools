using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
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
    static readonly Color Ink = Color.FromArgb(23, 37, 52);
    static readonly Color Muted = Color.FromArgb(88, 104, 126);
    static readonly Color Accent = Color.FromArgb(37, 99, 235);
    static readonly Color Navy = Color.FromArgb(23, 34, 53);
    readonly ToolContext context;
    readonly Dictionary<ToolSpec, Button> buttons = new Dictionary<ToolSpec, Button>();
    readonly Dictionary<ToolSpec, UserControl> panels = new Dictionary<ToolSpec, UserControl>();
    readonly Panel workspace = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
    readonly Label heading, description, version;
    readonly TextBox path;
    readonly Button choose, help;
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
        ForeColor = Ink;
        BackColor = Color.White;
        ClientSize = new Size(946, 604);
        MinimumSize = new Size(920, 632);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AllowDrop = true;
        if (initial == null && File.Exists(recent)) {
            try { initial = File.ReadAllText(recent); } catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        context = new ToolContext(IsPsd(initial) ? Path.GetFullPath(initial) : "", dataRoot);
        var nav = new Panel { Dock = DockStyle.Left, Size = new Size(196, 604), BackColor = Navy };
        var main = new Panel { Dock = DockStyle.Fill, Size = new Size(750,604), Padding = new Padding(26, 0, 26, 20) };
        Controls.Add(main);
        Controls.Add(nav);
        Caption(nav, "PSTools", 19, 18, 168, 42, 21, Color.White, true);
        Caption(nav, "工具", 21, 87, 142, 24, 9, Color.FromArgb(157, 178, 206));
        var footer = Caption(nav, "●   本地处理", 19, 552, 164, 30, 9, Color.FromArgb(129, 219, 191));
        footer.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        help = new Button {
            Name = "ToolHelp", Text = "使用说明", Bounds = new Rectangle(12, 506, 164, 36),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom, FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White, BackColor = Navy, Cursor = Cursors.Hand
        };
        help.FlatAppearance.BorderColor = Color.FromArgb(69, 88, 113);
        help.FlatAppearance.MouseOverBackColor = Color.FromArgb(47, 71, 107);
        help.Click += delegate { ShowToolHelp(currentTool); };
        nav.Controls.Add(help);

        var top = new Panel { Dock = DockStyle.Top, Size = new Size(698, 173) };
        main.Controls.Add(workspace);
        main.Controls.Add(top);
        heading = Caption(top, "", 0, 16, 460, 38, 16, Ink, true);
        description = Caption(top, "", 0, 56, 680, 26, 9.5f, Muted);
        description.Anchor |= AnchorStyles.Right;
        version = Caption(top, "", 566, 24, 130, 26, 9, Muted);
        version.TextAlign = ContentAlignment.MiddleRight;
        version.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Caption(top, "源文件", 0, 93, 95, 22, 9, Ink, true);
        path = new TextBox { Name = "SourcePath", ReadOnly = true, AllowDrop = true, BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(243,246,250), ForeColor = Ink, Dock = DockStyle.Fill, TabStop = false };
        var pathBox = new Panel { Bounds = new Rectangle(2, 121, 575, 35), BackColor = path.BackColor, Padding = new Padding(9,8,9,5) };
        pathBox.Anchor |= AnchorStyles.Right;
        pathBox.Controls.Add(path);
        top.Controls.Add(pathBox);
        choose = new Button { Name = "ChooseFile", Text = "选择 PSD…", Bounds = new Rectangle(588,121,108,35),
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Accent, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        choose.FlatAppearance.BorderColor = Color.FromArgb(187, 204, 228);
        top.Controls.Add(choose);
        choose.Click += delegate {
            using (var dialog = new OpenFileDialog { Filter = "PSD 文档|*.psd", CheckFileExists = true }) {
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
            Bounds = new Rectangle(0, 116, nav.Width, help.Top - 126), WrapContents = false, AutoScroll = true,
            FlowDirection = FlowDirection.TopDown, Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom
        };
        nav.Controls.Add(list);
        foreach (var item in Catalog.All) {
            ToolSpec spec = item;
            var button = new Button {
                Name = spec.Id, Text = spec.Title, UseMnemonic = false, Width = 164, Height = 44,
                Margin = new Padding(12, 2, 0, 4), Padding = new Padding(8, 0, 0, 0),
                FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                BackColor = Navy, ForeColor = Color.White, Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(47, 71, 107);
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

    void DisplayPath()
    {
        path.Text = context.FilePath == "" ? "选择文件，或将 PSD 拖到这里" : context.FilePath;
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
        foreach (var pair in buttons) pair.Value.BackColor = pair.Key == spec ? Accent : Navy;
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
                BackColor = Color.White, ForeColor = Ink, DetectUrls = false, Text = ReadHelp(spec.Id)
            };
            var bottom = new FlowLayoutPanel {
                Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft
            };
            var close = new Button { Text = "关闭", Size = new Size(88, 34), DialogResult = DialogResult.Cancel };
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
        Application.Run(new ToolsWindow(args.FirstOrDefault(), ToolContext.DefaultRoot));
    }
}
