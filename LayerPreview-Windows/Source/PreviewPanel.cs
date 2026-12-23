using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed class PreviewPanel : UserControl
{
    readonly ToolContext context;
    readonly TextBox search = new TextBox {
        Dock = DockStyle.Fill, AccessibleName = "搜索图层名称", BorderStyle = BorderStyle.None, BackColor = Color.White
    };
    readonly ListBox list = new ListBox {
        Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, FormattingEnabled = true,
        DrawMode = DrawMode.OwnerDrawFixed, AccessibleName = "可见图层"
    };
    readonly Label count = Caption();
    readonly Label title = Caption();
    readonly Label size = Caption();
    readonly CheckBox skip = new Ui.Check { Text = "跳过不透明背景层", Checked = true, Dock = DockStyle.Bottom, Height = 48 };
    readonly PreviewCanvas canvas = new PreviewCanvas { Dock = DockStyle.Fill };
    List<Item> layers;
    int revision;

    static Label Caption()
    {
        return new Label { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false,
                           TextAlign = ContentAlignment.MiddleLeft };
    }

    public PreviewPanel(ToolContext context)
    {
        this.context = context;
        BackColor = Ui.Bg;
        ForeColor = Ui.Ink;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        Dock = DockStyle.Fill;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var left = Ui.Card();
        left.Dock = DockStyle.Fill;
        left.Margin = new Padding(0, 0, 7, 0);
        left.Padding = new Padding(16, 1, 16, 2);
        count.Dock = DockStyle.Top;
        count.Height = 52;
        count.Font = new Font(Font, FontStyle.Bold);
        var filter = Ui.Field();
        filter.Dock = DockStyle.Top;
        filter.Height = Font.Height + 16;
        filter.Padding = new Padding(34, 8, 8, 6);
        filter.Paint += delegate(object s, PaintEventArgs e) {
            Ui.DrawIcon(e.Graphics, "search", Ui.Muted, new Rectangle(10, (filter.Height - 16) / 2, 16, 16));
        };
        var prompt = Caption();
        prompt.Text = "搜索图层名称";
        prompt.Dock = DockStyle.Left;
        prompt.Width = 100;
        prompt.ForeColor = Ui.Muted;
        prompt.Cursor = Cursors.IBeam;
        prompt.Click += delegate { search.Focus(); };
        filter.Click += delegate { search.Focus(); };
        search.GotFocus += delegate { prompt.Visible = false; };
        search.LostFocus += delegate { prompt.Visible = search.TextLength == 0; };
        filter.Controls.Add(search);
        filter.Controls.Add(prompt);
        var gap = new Panel { Dock = DockStyle.Top, Height = 10 };
        list.ItemHeight = Font.Height + 18;
        list.DrawItem += DrawLayer;
        left.Controls.AddRange(new Control[] { list, skip, gap, filter, count });
        grid.Controls.Add(left, 0, 0);

        var right = Ui.Card();
        right.Dock = DockStyle.Fill;
        right.Margin = new Padding(7, 0, 0, 0);
        right.Padding = new Padding(16, 1, 16, 2);
        var header = new Panel { Dock = DockStyle.Top, Height = count.Height };
        title.Font = count.Font;
        size.Dock = DockStyle.Right;
        size.TextAlign = ContentAlignment.MiddleRight;
        size.Width = 152;
        size.ForeColor = Ui.Muted;
        header.Controls.AddRange(new Control[] { title, size });
        Label note = Caption();
        note.Dock = DockStyle.Bottom;
        note.Height = skip.Height;
        note.Text = "显示已保存的图层像素，不含图层样式。";
        note.ForeColor = Ui.Muted;
        note.Font = new Font(Font.FontFamily, 9f);
        right.Controls.AddRange(new Control[] { canvas, header, note });
        grid.Controls.Add(right, 1, 0);
        Controls.Add(grid);
        list.Format += delegate(object sender, ListControlConvertEventArgs e) { e.Value = ((Item)e.ListItem).Name; };
        list.SelectedIndexChanged += delegate { ShowSelection(); };
        search.TextChanged += delegate {
            prompt.Visible = !search.Focused && search.TextLength == 0;
            if (layers != null) Filter();
        };
        skip.CheckedChanged += Reload;
        context.FileChanged += Reload;
        Load += Reload;
    }

    void DrawLayer(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var row = e.Bounds;
        e.Graphics.FillRectangle(Brushes.White, row);
        if (selected) Ui.Round(e.Graphics, Rectangle.Inflate(row, 0, -1), 7, Ui.Tint, Color.Transparent);
        Ui.DrawIcon(e.Graphics, "layers", selected ? Ui.Purple : Ui.Muted,
            new Rectangle(row.Left + 10, row.Top + (row.Height - 16) / 2, 16, 16));
        var label = new Rectangle(row.Left + 34, row.Top, row.Width - 42, row.Height);
        TextRenderer.DrawText(e.Graphics, list.GetItemText(list.Items[e.Index]), list.Font, label,
            selected ? Ui.Purple : Ui.Ink, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            context.FileChanged -= Reload;
            revision++;
            layers = null;
        }
        base.Dispose(disposing);
    }

    async void Reload(object sender, EventArgs e)
    {
        if (!IsHandleCreated) return;
        int current = ++revision;
        layers = null;
        list.Items.Clear();
        count.Text = "可见图层  0";
        title.Text = "图层内容";
        size.Text = "";
        search.Clear();
        search.Enabled = false;
        string path = context.FilePath;
        bool exclude = skip.Checked;
        if (String.IsNullOrEmpty(path)) {
            canvas.Set(null, "请选择已保存的 PSD 文件。");
            return;
        }
        canvas.Set(null, "正在读取图层…");
        try {
            List<Item> result = await Task.Run(() => PsdReader.Read(path, exclude));
            if (current != revision) return;
            layers = result;
            search.Enabled = layers.Count > 0;
            Filter();
        } catch (Exception error) {
            if (current == revision) canvas.Set(null, "无法读取图层\n" + error.Message);
        }
    }

    void Filter()
    {
        string query = search.Text.Trim();
        list.BeginUpdate();
        try {
            list.Items.Clear();
            foreach (Item layer in layers)
                if (layer.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) list.Items.Add(layer);
            count.Text = query.Length == 0 ? "可见图层  " + layers.Count :
                "匹配  " + list.Items.Count + " / " + layers.Count;
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            else {
                title.Text = "图层内容";
                size.Text = "";
                canvas.Set(null, layers.Count == 0 ? "没有可预览的可见图层。" : "没有匹配的图层。");
            }
        } finally { list.EndUpdate(); }
    }

    async void ShowSelection()
    {
        Item selected = list.SelectedItem as Item;
        if (selected == null) return;
        title.Text = selected.Name;
        size.Text = selected.W + " × " + selected.H + " px";
        canvas.Set(null, "正在预览…");
        try {
            Bitmap image = await Task.Run(() => PreviewCanvas.CreateImage(selected));
            if (IsDisposed || list.SelectedItem != selected) image.Dispose();
            else canvas.Set(image, "");
        } catch (Exception error) {
            if (!IsDisposed && list.SelectedItem == selected) canvas.Set(null, "无法显示预览\n" + error.Message);
        }
    }

    sealed class PreviewCanvas : Control
    {
        Bitmap image;
        string message = "";
        public PreviewCanvas()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Ui.Bg;
            ForeColor = Ui.Muted;
        }

        // 只在复制时固定原始 BGRA 数据，限制大图的预览内存和重绘开销。
        public static Bitmap CreateImage(Item item)
        {
            double scale = Math.Min(1.0, 1600.0 / Math.Max(item.W, item.H));
            GCHandle pin = GCHandle.Alloc(item.Bgra, GCHandleType.Pinned);
            try {
                using (var source = new Bitmap(item.W, item.H, item.W * 4, PixelFormat.Format32bppArgb, pin.AddrOfPinnedObject()))
                    return new Bitmap(source, Math.Max(1, (int)(scale * item.W)), Math.Max(1, (int)(scale * item.H)));
            } finally { pin.Free(); }
        }

        public void Set(Bitmap next, string text)
        {
            if (image != null) image.Dispose();
            image = next;
            message = text;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && image != null) { image.Dispose(); image = null; }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (image == null) {
                const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak |
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                var bounds = Rectangle.Inflate(ClientRectangle, -12, -12);
                int height = TextRenderer.MeasureText(e.Graphics, message, Font, bounds.Size, flags).Height;
                if (bounds.Height > height + 80) {
                    int top = (Height - height - 68) / 2;
                    Ui.Round(e.Graphics, new Rectangle((Width - 54) / 2, top, 54, 54), 16, Ui.Tint, Color.Transparent);
                    Ui.DrawIcon(e.Graphics, "layers", Ui.Purple, new Rectangle((Width - 26) / 2, top + 14, 26, 26));
                    bounds.Y = top + 68;
                    bounds.Height = height;
                }
                TextRenderer.DrawText(e.Graphics, message, Font, bounds, ForeColor, flags | TextFormatFlags.VerticalCenter);
                return;
            }
            using (var tile = new Bitmap(24, 24)) {
                using (Graphics g = Graphics.FromImage(tile)) {
                    g.Clear(BackColor);
                    g.FillRectangle(Brushes.White, 0, 0, 12, 12);
                    g.FillRectangle(Brushes.White, 12, 12, 12, 12);
                }
                using (var brush = new TextureBrush(tile)) e.Graphics.FillRectangle(brush, ClientRectangle);
            }
            double fit = Math.Min(4.0, Math.Min((Width - 24.0) / image.Width, (Height - 24.0) / image.Height));
            if (fit <= 0) return;
            int w = Math.Max(1, (int)(image.Width * fit)), h = Math.Max(1, (int)(image.Height * fit));
            e.Graphics.InterpolationMode = fit >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(image, (Width - w) / 2, (Height - h) / 2, w, h);
        }
    }
}
