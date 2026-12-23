using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Shared visual language for the shell and tool panels. Keep native controls for keyboard input.
internal static class Ui
{
    public static readonly Color Bg = Color.FromArgb(245,246,250);
    public static readonly Color Ink = Color.FromArgb(32,36,55);
    public static readonly Color Muted = Color.FromArgb(101,110,133);
    public static readonly Color Line = Color.FromArgb(226,229,238);
    public static readonly Color Edge = Color.FromArgb(213,218,231);
    public static readonly Color Purple = Color.FromArgb(105,83,232);
    public static readonly Color Tint = Color.FromArgb(239,236,255);
    public static readonly Color Disabled = Color.FromArgb(144,151,169);

    public static void Round(Graphics g, Rectangle box, int radius, Color fill, Color border)
    {
        if (box.Width < 2 || box.Height < 2) return;
        int d = Math.Min(2 * radius, Math.Min(box.Width, box.Height)-1);
        int right = box.Right - d - 1, bottom = box.Bottom - d - 1;
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = new GraphicsPath()) {
            p.AddArc(box.X, box.Y, d, d, 180, 90);
            p.AddArc(right, box.Y, d, d, 270, 90);
            p.AddArc(right, bottom, d, d, 0, 90);
            p.AddArc(box.X, bottom, d, d, 90, 90);
            p.CloseFigure();
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            if (border.A > 0) using (var pen = new Pen(border)) g.DrawPath(pen, p);
        }
        g.SmoothingMode = mode;
    }

    public static void DrawIcon(Graphics g, string icon, Color color, Rectangle bounds)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 24f, bounds.Height / 24f);
        using (var p = new Pen(color, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) {
            switch (icon) {
                case "layers":
                    g.DrawPolygon(p, new[] { new Point(2,7),new Point(12,2),new Point(22,7),new Point(12,12) });
                    for (int y = 12; y < 18; y+=5) g.DrawLines(p, new[] { new Point(2,y),new Point(12,y+5),new Point(22,y) });
                    break;
                case "image":
                    g.DrawRectangle(p, 3, 3, 18, 18);
                    g.DrawEllipse(p, 7, 7, 3, 3);
                    g.DrawLines(p, new[] { new Point(5,21),new Point(15,11),new Point(21,17) });
                    break;
                case "search":
                    g.DrawEllipse(p, 3,3,14,14); g.DrawLine(p,15,15,21,21); break;
                case "export":
                    g.DrawLines(p, new[] { new Point(14,4),new Point(21,4),new Point(21,11) });
                    g.DrawLine(p,21,4,11,14);
                    g.DrawLines(p, new[] { new Point(9,5),new Point(3,5),new Point(3,21),new Point(19,21),new Point(19,15) });
                    break;
                case "download":
                    g.DrawLine(p,12,3,12,15);
                    g.DrawLines(p, new[] { new Point(7,10),new Point(12,15),new Point(17,10) });
                    g.DrawLines(p, new[] { new Point(3,15),new Point(3,21),new Point(21,21),new Point(21,15) });
                    break;
                case "folder":
                    g.DrawPolygon(p, new[] { new Point(2,5),new Point(9,5),new Point(11,8),new Point(22,8),new Point(22,20),new Point(2,20) });
                    break;
                case "stroke":
                    g.DrawPolygon(p, new[] { new Point(4,15),new Point(16,3),new Point(21,8),new Point(9,20),new Point(3,21) });
                    g.DrawLine(p,13,6,18,11); g.DrawLine(p,14,21,21,21); break;
                case "canvas":
                    g.DrawLines(p, new[] { new Point(6,2),new Point(6,18),new Point(22,18) });
                    g.DrawLines(p, new[] { new Point(2,6),new Point(18,6),new Point(18,22) });
                    break;
                case "help":
                    g.DrawEllipse(p,2,2,20,20); g.DrawArc(p,9,6,6,6,190,260); g.DrawLine(p,12,12,12,13);
                    g.DrawLine(p,12,17,12,17.3f); break;
                case "info":
                    g.DrawEllipse(p,2,2,20,20); g.DrawLine(p,12,11,12,16); g.DrawLine(p,12,7,12,7.3f); break;
                case "down":
                    g.DrawLines(p, new[] { new Point(6,9),new Point(12,15),new Point(18,9) }); break;
                case "check":
                    g.DrawLines(p, new[] { new Point(5,12),new Point(10,17),new Point(20,7) }); break;
            }
        }
        g.Restore(state);
    }

    sealed class Surface : Panel
    {
        readonly bool field;
        public Surface(bool field)
        {
            this.field = field;
            DoubleBuffered = ResizeRedraw = true;
            BackColor = Color.White;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Bg : Parent.BackColor);
            Round(e.Graphics, ClientRectangle, field ? 7 : 13, Enabled ? BackColor : Bg,
                !field ? Line : ContainsFocus ? Purple : Edge);
        }

        protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); Invalidate(); }
    }

    public static Panel Card() { return new Surface(false); }
    public static Panel Field() { return new Surface(true); }

    public sealed class Action : Button
    {
        public string Icon;
        public bool Primary, Navigation, Selected;
        public bool Quiet { get; set; }
        bool over;
        public Action()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            DoubleBuffered = ResizeRedraw = true;
            UseMnemonic = false;
            ForeColor = Ink;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color bg = Parent.BackColor;
            bool hot = over && Enabled;
            Color face = Primary ? (hot ? Color.FromArgb(86,64,211) : Purple) :
                Selected ? Tint : hot ? Bg : Navigation || Quiet ? bg : Color.White;
            Color ink = !Enabled ? Disabled : Primary ? Color.White : Selected || hot ? Purple : ForeColor;
            Color edge = Primary || Quiet || Navigation ? Color.Transparent : hot ? Purple : Edge;
            var g = e.Graphics;
            g.Clear(bg);
            Round(g, ClientRectangle, 8, Enabled ? face : Bg, edge);
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            int x = Navigation ? 15 : 0;
            if (Icon != null) {
                int d = Navigation ? 20 : 18;
                if (!Navigation) x = (Width - TextRenderer.MeasureText(g, Text, Font, new Size(Width,Height), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width - d - 8) / 2;
                DrawIcon(g, Icon, ink, new Rectangle(x,(Height-d)/2,d,d));
                x += d + (Navigation ? 12 : 8);
            } else if (!Navigation) flags |= TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x,0,Width-x,Height), ink, flags);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle,-4,-4), ink, face);
        }
    }

    public sealed class Check : CheckBox
    {
        public Check() { Cursor = Cursors.Hand; DoubleBuffered = ResizeRedraw = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            var rect = new Rectangle(1,(Height-16)/2,16,16);
            Round(g, rect, 4, Checked ? Enabled ? Purple : Disabled : Color.White, Checked ? Color.Transparent : Disabled);
            if (Checked) DrawIcon(g, "check", Color.White, rect);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(24,0,Width-24,Height), Enabled ? ForeColor : Disabled,
                TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
        }
    }

    // Retain ComboBox selection, keyboard navigation and the system drop-down.
    public sealed class Choice : ComboBox
    {
        string unselectedText = "";
        public string UnselectedText
        {
            get { return unselectedText; }
            set {
                if (unselectedText == value) return;
                unselectedText = value;
                Invalidate();
            }
        }

        public Choice()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 29;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? Tint : Color.White)) e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, Rectangle.Inflate(e.Bounds, -8, 0),
                selected ? Purple : Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            Round(g, ClientRectangle, 7, Enabled ? Color.White : Bg, Focused ? Purple : Edge);
            DrawIcon(g, "down", Enabled ? Muted : Disabled, new Rectangle(Width-28,(Height-18)/2,18,18));
            TextRenderer.DrawText(g, SelectedIndex < 0 ? UnselectedText : Text, Font, new Rectangle(9,0,Width-38,Height), Enabled ? Ink : Disabled,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }
}
