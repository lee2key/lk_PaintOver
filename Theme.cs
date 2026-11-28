using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PaintOver
{
    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(46, 46, 46), Surface = Color.FromArgb(59, 59, 59),
            Border = Color.FromArgb(76, 76, 76), Field = Color.FromArgb(84, 84, 84), Dropdown = Color.FromArgb(40, 40, 40),
            Text = Color.FromArgb(224, 224, 224), Accent = Color.FromArgb(71, 114, 179), Button = Color.FromArgb(80, 80, 80),
            Hover = Color.FromArgb(96, 96, 96), PrimaryHover = Color.FromArgb(83, 130, 196), Pressed = Color.FromArgb(62, 94, 140),
            Focus = Color.FromArgb(140, 170, 210);
        // Additional semantic colors, separate from the reference palette.
        public static readonly Color Disabled = Color.FromArgb(173, 173, 173), Error = Color.FromArgb(255, 184, 174);
        public static float Scale(Control c) { SettingsWindow settings = c.FindForm() as SettingsWindow; return (settings == null ? c.DeviceDpi : settings.LayoutDpi) / 96f; }
        public static void Box(Graphics g, RectangleF rect, float radius, Color fill, Color border)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                FillRounded(g, rect, radius, border);
                if (fill == border) return;

                // Inset the fill instead of centering a stroke on the edge.
                rect.Inflate(-1, -1);
                FillRounded(g, rect, radius - 1, fill);
            }
            finally { g.Restore(state); }
        }

        private static void FillRounded(Graphics g, RectangleF rect, float radius, Color color)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            float diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            using (var brush = new SolidBrush(color))
            using (var path = new GraphicsPath())
            {
                if (diameter <= 0) path.AddRectangle(rect);
                else
                {
                    path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
                    path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
                    path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
                    path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
                    path.CloseFigure();
                }
                g.FillPath(brush, path);
            }
        }
    }
    internal sealed class ThemeCard : Panel
    {
        internal int ContentTop { get { return (int)Math.Round(24 * Theme.Scale(this)) + Font.Height; } }
        public ThemeCard() { DoubleBuffered = true; BackColor = Theme.Surface; ForeColor = Theme.Text; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Theme.Background : Parent.BackColor);
            Theme.Box(e.Graphics, new RectangleF(0, 0, Width, Height), 9 * Theme.Scale(this), Theme.Surface, Theme.Border);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float s = Theme.Scale(this);
            using (Font font = new Font("Segoe UI Semibold", Font.Size, FontStyle.Regular, Font.Unit))
                TextRenderer.DrawText(e.Graphics, Text, font, new Rectangle((int)Math.Round(12 * s), (int)Math.Round(12 * s), Width - (int)Math.Round(24 * s), Font.Height), Theme.Text, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }
    internal class ThemeButton : Button
    {
        public bool Primary { get; set; }
        public bool ShowSaveIcon { get; set; }
        private bool hover, pressed;
        public ThemeButton() { FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) pressed = true; Invalidate(); base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { pressed = false; Invalidate(); base.OnKeyUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Color fill = pressed ? Theme.Pressed : hover ? (Primary ? Theme.PrimaryHover : Theme.Hover) : Primary ? Theme.Accent : Theme.Button;
            Theme.Box(e.Graphics, new RectangleF(0, 0, Width, Height), 4 * Theme.Scale(this), fill, Focused ? Theme.Focus : fill);
            if (ShowSaveIcon)
            {
                float scale = Theme.Scale(this);
                int iconWidth = (int)Math.Round(14 * scale);
                int gap = (int)Math.Round(7 * scale);
                int textWidth = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int left = (Width - iconWidth - gap - textWidth) / 2;
                GraphicsState state = e.Graphics.Save();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.TranslateTransform(left, (Height - iconWidth) / 2f);
                e.Graphics.ScaleTransform(scale, scale);
                using (var pen = new Pen(Theme.Text, 1.4f) { LineJoin = LineJoin.Round })
                {
                    e.Graphics.DrawPolygon(pen, new[] { new PointF(2.1f, 1.4f), new PointF(10.5f, 1.4f), new PointF(12.6f, 3.5f), new PointF(12.6f, 12.6f), new PointF(2.1f, 12.6f) });
                    e.Graphics.DrawLines(pen, new[] { new PointF(4.9f, 1.4f), new PointF(4.9f, 5.32f), new PointF(9.52f, 5.32f), new PointF(9.52f, 1.4f) });
                    e.Graphics.DrawLines(pen, new[] { new PointF(4.62f, 12.6f), new PointF(4.62f, 8.4f), new PointF(10.08f, 8.4f), new PointF(10.08f, 12.6f) });
                }
                e.Graphics.Restore(state);
                TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(left + iconWidth + gap, 0, textWidth, Height), Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                return;
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? Theme.Text : Theme.Disabled, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }
    internal static class Shortcut
    {
        public static bool IsValid(Keys key)
        {
            Keys code = key & Keys.KeyCode;
            if (!Enum.IsDefined(typeof(Keys), code)) return false;
            if ((key & ~(Keys.KeyCode | Keys.Control | Keys.Alt | Keys.Shift)) != 0) return false;
            return (code >= Keys.A && code <= Keys.Z) || (code >= Keys.D0 && code <= Keys.D9) ||
                (code >= Keys.F1 && code <= Keys.F24) || (code >= Keys.NumPad0 && code <= Keys.Divide) ||
                code == Keys.Space || code == Keys.Tab || code == Keys.Enter ||
                code == Keys.Insert || code == Keys.Delete || code == Keys.Home || code == Keys.End ||
                code == Keys.PageUp || code == Keys.PageDown || (code >= Keys.Left && code <= Keys.Down) ||
                code == Keys.Back || (code >= Keys.OemSemicolon && code <= Keys.OemBackslash);
        }
        public static string Display(Keys key) { return new KeysConverter().ConvertToInvariantString(key); }
        public static uint Modifiers(Keys key)
        {
            return 0x4000u | ((key & Keys.Alt) != 0 ? 1u : 0) | ((key & Keys.Control) != 0 ? 2u : 0) | ((key & Keys.Shift) != 0 ? 4u : 0);
        }
    }
    internal sealed class ShortcutButton : ThemeButton
    {
        private Keys selectedKey = Preferences.DefaultStartKey;
        public bool Capturing { get; private set; }
        public event Action ShortcutChanged;
        public Keys SelectedKey { get { return selectedKey; } set { selectedKey = value; Text = Shortcut.Display(value); } }
        public void Accept(Keys key)
        {
            bool changed = selectedKey != key;
            SelectedKey = key; Capturing = false;
            if (changed && ShortcutChanged != null) ShortcutChanged();
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Capturing = true; Text = "Press Shortcut..."; Focus(); }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (Capturing)
            {
                if ((keyData & Keys.KeyCode) == Keys.Escape) { Accept(selectedKey); return true; }
                if (Shortcut.IsValid(keyData)) Accept(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void OnLostFocus(EventArgs e) { if (Capturing) Accept(selectedKey); base.OnLostFocus(e); }
    }
    internal sealed class ThemeCheckBox : CheckBox
    {
        public ThemeCheckBox() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); ForeColor = Theme.Text; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            float s = Theme.Scale(this), size = 15 * s, top = (Height - size) / 2;
            Theme.Box(e.Graphics, new RectangleF(0, top, size, size), 4 * s, Checked ? Theme.Accent : Theme.Field, Focused ? Theme.Focus : Checked ? Theme.Accent : Theme.Field);
            if (Checked) using (Pen pen = new Pen(Theme.Text, 1.6f * s)) e.Graphics.DrawLines(pen, new PointF[] { new PointF(3 * s, top + 8 * s), new PointF(6 * s, top + 11 * s), new PointF(12 * s, top + 4 * s) });
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle((int)(27 * s), 0, Width - (int)(27 * s), Height), Enabled ? Theme.Text : Theme.Disabled, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
