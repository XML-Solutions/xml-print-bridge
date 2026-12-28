using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace XmlPrintBridge
{
    /// <summary>XML Studio brand book, edition 02: palette and typefaces.</summary>
    static class Theme
    {
        public static readonly Color Base = Color.FromArgb(0x0A, 0x0B, 0x0D), Surface = Color.FromArgb(0x12, 0x14, 0x18),
            Raised = Color.FromArgb(0x1D, 0x21, 0x28), Line = Color.FromArgb(0x2B, 0x31, 0x3B), Edge = Color.FromArgb(0x64, 0x74, 0x8B), Emerald = Color.FromArgb(0, 0xE5, 0x99),
            EmeraldHover = Color.FromArgb(0x2E, 0xFF, 0xB5), Snow = Color.FromArgb(0xF8, 0xFA, 0xFC), Slate = Color.FromArgb(0xCB, 0xD5, 0xE1),
            Muted = Color.FromArgb(0x94, 0xA3, 0xB8), Warning = Color.FromArgb(0xFB, 0xBF, 0x24), Danger = Color.FromArgb(0xF8, 0x71, 0x71);
        public static Font Text { get; private set; }
        public static Font Strong { get; private set; }
        public static Font Title { get; private set; }
        public static Font Mono { get; private set; }
        static readonly PrivateFontCollection Files = new PrivateFontCollection();

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern int AddFontResourceExW(string file, uint flags, IntPtr reserved);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string app, string ids);

        public static void Load()
        {
            var folder = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "fonts");
            foreach (var name in new[] { "PlusJakartaSans-Regular.ttf", "PlusJakartaSans-Bold.ttf", "JetBrainsMono-Regular.ttf" })
            {
                try
                {
                    // GDI and GDI+ keep separate private font lists.
                    AddFontResourceExW(Path.Combine(folder, name), 0x10, IntPtr.Zero);
                    Files.AddFontFile(Path.Combine(folder, name));
                }
                catch (Exception error) { Log.Write("Typeface not available: " + error.Message); }
            }
            Text = Make("Plus Jakarta Sans", "Segoe UI", 9.75f, FontStyle.Regular);
            Strong = Make("Plus Jakarta Sans", "Segoe UI", 9.75f, FontStyle.Bold);
            Title = Make("Plus Jakarta Sans", "Segoe UI", 11f, FontStyle.Bold);
            Mono = Make("JetBrains Mono", "Consolas", 9.75f, FontStyle.Regular);
        }

        static Font Make(string family, string fallback, float size, FontStyle style)
        {
            foreach (var item in Files.Families)
                if (item.Name == family && item.IsStyleAvailable(style)) return new Font(item, size, style);
            return new Font(fallback, size, style);
        }

        public static void DarkFrame(Form form)
        {
            var on = 1;
            try { DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int)); }
            catch (DllNotFoundException) { }
        }

        public static void DarkScroll(Control control)
        {
            try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); }
            catch (DllNotFoundException) { }
        }

        public static GraphicsPath Round(RectangleF box, float radius)
        {
            var path = new GraphicsPath();
            var d = Math.Min(radius * 2, Math.Min(box.Width, box.Height));
            path.AddArc(box.X, box.Y, d, d, 180, 90);
            path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
            path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
            path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Box(Graphics canvas, Rectangle bounds, Color fill, Color line, float radius, float width = 1)
        {
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(new RectangleF(bounds.X + width / 2, bounds.Y + width / 2, bounds.Width - width - 0.5f, bounds.Height - width - 0.5f), radius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(line, width))
            {
                canvas.FillPath(brush, path);
                canvas.DrawPath(pen, path);
            }
            canvas.SmoothingMode = SmoothingMode.Default;
        }

        public static int Px(Control control, int value) => value * control.DeviceDpi / 96;
    }

    sealed class FlatButton : Button
    {
        readonly bool primary;
        bool hover, down, byMouse;

        public FlatButton(string text, bool primary = false)
        {
            this.primary = primary;
            Text = text;
            Font = Theme.Strong;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Margin = new Padding(0, 0, 8, 0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public override Size GetPreferredSize(Size proposed) =>
            new Size(TextRenderer.MeasureText(Text, Font).Width + Theme.Px(this, 24), Theme.Px(this, 34));
        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = byMouse = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { byMouse = false; base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            var fill = !Enabled ? Theme.Surface : primary ? (hover && !down ? Theme.EmeraldHover : Theme.Emerald)
                : down ? Theme.Line : hover ? Theme.Line : Theme.Raised;
            var line = Focused && !byMouse ? (primary ? Theme.Snow : Theme.Emerald) : !Enabled || !primary ? Theme.Line : fill;
            Theme.Box(e.Graphics, ClientRectangle, fill, line, Theme.Px(this, 6), Focused && !byMouse ? 2 : 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle,
                !Enabled ? Color.FromArgb(0x64, 0x74, 0x8B) : primary ? Theme.Base : Theme.Snow,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    sealed class Toggle : CheckBox
    {
        // The focus ring is for the keyboard. A click does not need it.
        bool byMouse;

        protected override void OnMouseDown(MouseEventArgs e) { byMouse = true; base.OnMouseDown(e); }
        protected override void OnLostFocus(EventArgs e) { byMouse = false; base.OnLostFocus(e); Invalidate(); }

        public Toggle(string text)
        {
            Text = text;
            AutoSize = true;
            Font = Theme.Text;
            Cursor = Cursors.Hand;
            Anchor = AnchorStyles.Left;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public override Size GetPreferredSize(Size proposed) =>
            new Size(TextRenderer.MeasureText(Text, Font).Width + Theme.Px(this, 44), Theme.Px(this, 26));

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            int w = Theme.Px(this, 34), h = Theme.Px(this, 18), y = (Height - h) / 2;
            var focus = Focused && !byMouse;
            Theme.Box(e.Graphics, new Rectangle(0, y, w, h), Checked ? Theme.Emerald : Theme.Raised,
                focus ? Theme.Snow : Checked ? Theme.Emerald : Color.FromArgb(0x64, 0x74, 0x8B), h, focus ? 2 : 1);
            var knob = h - Theme.Px(this, 6);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(Checked ? Theme.Base : Theme.Slate))
                e.Graphics.FillEllipse(brush, Checked ? w - knob - Theme.Px(this, 3) - 1 : Theme.Px(this, 3), y + (h - knob) / 2f - 0.5f, knob, knob);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(w + Theme.Px(this, 6), 0, Width - w, Height), Theme.Slate,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
    }

    /// <summary>Borderless text box inside a rounded field.</summary>
    sealed class Field : Panel
    {
        public readonly TextBox Input = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Raised, ForeColor = Theme.Snow };

        public Field(bool mono = false)
        {
            Input.Font = mono ? Theme.Mono : Theme.Text;
            BackColor = Theme.Base;
            Height = 34;
            Dock = DockStyle.Top;
            Margin = new Padding(0, 0, 8, 0);
            DoubleBuffered = true;
            Cursor = Cursors.IBeam;
            Controls.Add(Input);
            Input.Enter += (s, e) => Invalidate();
            Input.Leave += (s, e) => Invalidate();
            Click += (s, e) => Input.Focus();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var side = Theme.Px(this, 10);
            // The automatic height of a borderless box is too short for these typefaces.
            Input.AutoSize = false;
            var tall = Math.Min(Height - Theme.Px(this, 4), TextRenderer.MeasureText("Ág", Input.Font).Height + Theme.Px(this, 4));
            Input.SetBounds(side, (Height - tall) / 2, Width - side * 2, tall);
        }

        protected override void OnPaint(PaintEventArgs e) =>
            Theme.Box(e.Graphics, ClientRectangle, Theme.Raised, Input.Focused ? Theme.Emerald : Theme.Edge, Theme.Px(this, 6));
    }

    sealed class Picker : ComboBox
    {
        public Picker()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = Theme.Px(this, 28);
            Dock = DockStyle.Top;
            Font = Theme.Text;
            BackColor = Theme.Raised;
            ForeColor = Theme.Snow;
            Margin = new Padding(0, 0, 8, 0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Theme.Box(e.Graphics, ClientRectangle, Theme.Raised, Focused ? Theme.Emerald : Theme.Edge, Theme.Px(this, 6));
            var arrow = Theme.Px(this, 28);
            TextRenderer.DrawText(e.Graphics, SelectedItem == null ? Language.T("Choose a printer", "Elige una impresora") : (string)SelectedItem, Font,
                new Rectangle(Theme.Px(this, 8), 0, Width - arrow - Theme.Px(this, 8), Height), SelectedItem == null ? Theme.Muted : Theme.Snow,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float x = Width - arrow / 2f - Theme.Px(this, 4), y = Height / 2f, s = Theme.Px(this, 4);
            using (var pen = new Pen(Theme.Slate, Theme.Px(this, 2)))
                e.Graphics.DrawLines(pen, new[] { new PointF(x - s, y - s / 2), new PointF(x, y + s / 2), new PointF(x + s, y - s / 2) });
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var active = (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(active ? Theme.Line : Theme.Raised)) e.Graphics.FillRectangle(brush, e.Bounds);
            var box = e.Bounds;
            box.Inflate(-Theme.Px(this, 8), 0);
            TextRenderer.DrawText(e.Graphics, (string)Items[e.Index], Font, box, Theme.Snow,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Groups controls with space and a heading. It draws no box.</summary>
    sealed class Section : TableLayoutPanel
    {
        readonly bool line;

        public Section(int columns, bool line = false)
        {
            this.line = line;
            ColumnCount = columns;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var i = 1; i < columns; i++) ColumnStyles.Add(new ColumnStyle());
            BackColor = Theme.Base;
            Dock = DockStyle.Fill;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (line) using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, 0, 0, Width, 0);
        }
    }

    sealed class JobList : ListView
    {
        public JobList()
        {
            View = View.Details;
            FullRowSelect = true;
            MultiSelect = false;
            HideSelection = false;
            OwnerDraw = true;
            BorderStyle = BorderStyle.None;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            Dock = DockStyle.Fill;
            BackColor = Theme.Base;
            ForeColor = Theme.Snow;
            Font = Theme.Text;
            DoubleBuffered = true;
            // The only way to set the row height of a details list.
            SmallImageList = new ImageList { ImageSize = new Size(1, Theme.Px(this, 30)) };
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkScroll(this); }

        public void Fit(params int[] widths)
        {
            var left = ClientSize.Width;
            for (var i = 1; i < Columns.Count; i++) { Columns[i].Width = Theme.Px(this, widths[i]); left -= Columns[i].Width; }
            Columns[0].Width = Theme.Px(this, widths[0]);
            Columns[1].Width = Math.Max(Theme.Px(this, 80), Columns[1].Width + left - Columns[0].Width);
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using (var brush = new SolidBrush(Theme.Base)) e.Graphics.FillRectangle(brush, e.Bounds);
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            Draw(e.Graphics, e.Header.Text, Theme.Text, e.Bounds, Theme.Muted);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            using (var brush = new SolidBrush(e.Item.Selected ? Theme.Line : Theme.Base)) e.Graphics.FillRectangle(brush, e.Bounds);
            Draw(e.Graphics, e.SubItem.Text, e.ColumnIndex == 0 ? Theme.Mono : Theme.Text, e.Bounds, e.ColumnIndex == 3 ? e.SubItem.ForeColor : Theme.Slate);
        }

        void Draw(Graphics canvas, string text, Font font, Rectangle box, Color color)
        {
            box.Inflate(-Theme.Px(this, 6), 0);
            TextRenderer.DrawText(canvas, text, font, box, color, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    sealed class DarkMenu : ProfessionalColorTable
    {
        public static void Apply(ContextMenuStrip menu)
        {
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenu()) { RoundedEdges = false };
            menu.ShowImageMargin = false;
            menu.Font = Theme.Text;
            foreach (ToolStripItem item in menu.Items) item.ForeColor = Theme.Snow;
        }
        public override Color ToolStripDropDownBackground => Theme.Surface;
        public override Color MenuBorder => Theme.Line;
        public override Color MenuItemBorder => Theme.Line;
        public override Color MenuItemSelected => Theme.Line;
        public override Color MenuItemSelectedGradientBegin => Theme.Line;
        public override Color MenuItemSelectedGradientEnd => Theme.Line;
        public override Color SeparatorDark => Theme.Line;
        public override Color SeparatorLight => Theme.Line;
    }

    static class Prompt
    {
        /// <summary>Shows a message. With an action, returns true only when the user chooses it.</summary>
        public static bool Show(IWin32Window owner, string text, string action = null)
        {
            using (var form = new Form
            {
                Text = "XML Print Bridge", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, BackColor = Theme.Surface, ForeColor = Theme.Snow,
                Font = Theme.Text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
            })
            {
                Theme.DarkFrame(form);
                var stack = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, BackColor = Theme.Surface, Padding = new Padding(Theme.Px(form, 20)) };
                stack.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(Theme.Px(form, 400), 0), Margin = new Padding(0, 0, 0, 18) });
                var bar = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = Padding.Empty, BackColor = Theme.Surface };
                var close = new FlatButton(action == null ? Language.T("OK", "Entendido") : Language.T("Back", "Volver"), action == null) { DialogResult = DialogResult.Cancel };
                bar.Controls.Add(close);
                if (action != null) bar.Controls.Add(new FlatButton(action, true) { DialogResult = DialogResult.OK });
                stack.Controls.Add(bar);
                form.Controls.Add(stack);
                form.CancelButton = close;
                form.ActiveControl = close;
                return form.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }
}
