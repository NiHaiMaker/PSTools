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
    readonly TextBox search = new TextBox { Dock = DockStyle.Fill, AccessibleName = "搜索图层名称" };
    readonly ListBox list = new ListBox {
        Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, FormattingEnabled = true
    };
    readonly Label count = Caption();
    readonly Label title = Caption();
    readonly Label size = Caption();
    readonly CheckBox skip = new CheckBox { Text = "跳过不透明背景层", Checked = true, Dock = DockStyle.Fill };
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
        BackColor = Color.White;
        ForeColor = Color.FromArgb(23, 37, 52);
        Font = new Font("Microsoft YaHei UI", 9.5f);
        Dock = DockStyle.Fill;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Font.Height + 16));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Font.Height + 16));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Font.Height + 16));
        var filter = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Font.Height * 3));
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Label label = Caption();
        label.Text = "搜索";
        filter.Controls.Add(label, 0, 0);
        filter.Controls.Add(search, 1, 0);
        grid.Controls.Add(filter, 0, 0);
        grid.Controls.Add(count, 0, 1);
        grid.Controls.Add(list, 0, 2);
        grid.Controls.Add(skip, 0, 3);
        grid.Controls.Add(title, 1, 0);
        grid.Controls.Add(size, 1, 1);
        grid.Controls.Add(canvas, 1, 2);
        Label note = Caption();
        note.Text = "显示已保存的图层像素，不含图层样式。";
        grid.Controls.Add(note, 1, 3);
        Controls.Add(grid);
        count.ForeColor = size.ForeColor = Color.FromArgb(37, 99, 235);
        note.ForeColor = Color.FromArgb(80, 97, 117);
        list.Format += delegate(object sender, ListControlConvertEventArgs e) { e.Value = ((Item)e.ListItem).Name; };
        list.SelectedIndexChanged += delegate { ShowSelection(); };
        search.TextChanged += delegate { if (layers != null) Filter(); };
        skip.CheckedChanged += Reload;
        context.FileChanged += Reload;
        Load += Reload;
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
        title.Text = size.Text = count.Text = "";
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
                title.Text = size.Text = "";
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
            BackColor = Color.FromArgb(243, 246, 250);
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
                TextRenderer.DrawText(e.Graphics, message, Font, Rectangle.Inflate(ClientRectangle, -12, -12),
                    ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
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
