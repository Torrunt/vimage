using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace vimage.UI
{
    /// <summary>Renders a ToolStrip menu to look like the Windows 11 context menu.</summary>
    internal sealed class Win11MenuRenderer : ToolStripProfessionalRenderer
    {
        private const string GlyphCheck = "\uE73E";
        private const string GlyphChevronRight = "\uE76C";

        private static readonly string? GlyphFontName = new[]
        {
            "Segoe Fluent Icons",
            "Segoe MDL2 Assets",
        }.FirstOrDefault(name =>
        {
            using var fonts = new InstalledFontCollection();
            return fonts.Families.Any(f => f.Name == name);
        });

        private Font? GlyphFont;

        public bool Dark { get; set; }

        public Color Back => Dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249);
        public Color Fore => Dark ? Color.White : Color.Black;
        public Color Hover => Dark ? Color.FromArgb(61, 61, 61) : Color.FromArgb(234, 234, 234);
        private Color Disabled =>
            Dark ? Color.FromArgb(120, 120, 120) : Color.FromArgb(160, 160, 160);
        private Color Separator =>
            Dark ? Color.FromArgb(64, 64, 64) : Color.FromArgb(229, 229, 229);

        public Win11MenuRenderer(bool dark)
        {
            Dark = dark;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) =>
            e.Graphics.Clear(e.ToolStrip.BackColor);

        // DWM border colour and rounded corners are only supported on Windows 11 (build 22000+)
        private static readonly bool DwmDrawsBorder = OperatingSystem.IsWindowsVersionAtLeast(
            10,
            0,
            22000
        );

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (DwmDrawsBorder)
                return; // On Windows 11 the border and corners are drawn by DWM
            // On earlier versions of Windows, draw a plain border
            using var pen = new Pen(Separator);
            var bounds = e.ToolStrip.ClientRectangle;
            e.Graphics.DrawRectangle(pen, 0, 0, bounds.Width - 1, bounds.Height - 1);
        }

        // No grey gutter
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var item = e.Item;
            if (e.ToolStrip is null)
                return;
            bool hovered = item.Enabled && (item.Selected || item.Pressed);
            bool customBack = item.BackColor != e.ToolStrip.BackColor;
            if (!hovered && !customBack)
                return;

            var color = customBack ? item.BackColor : Hover;
            if (hovered && customBack)
                color = Dark ? ControlPaint.Light(color, 0.2f) : ControlPaint.Dark(color, 0.05f);

            int inset = e.ToolStrip.LogicalToDeviceUnits(4);
            int radius = e.ToolStrip.LogicalToDeviceUnits(4);
            var rect = new Rectangle(inset, 1, item.Width - (inset * 2), item.Height - 2);

            using var path = RoundedRect(rect, radius);
            using var brush = new SolidBrush(color);
            var oldMode = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
            e.Graphics.SmoothingMode = oldMode;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? e.Item.ForeColor : Disabled;
            // Layout ignores the item's vertical padding, so centre the text in the whole item
            e.TextRectangle = CenterVertically(e.TextRectangle, e.Item);
            e.TextFormat |= TextFormatFlags.VerticalCenter;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(Separator);
            e.Graphics.DrawLine(pen, 0, y, e.Item.Width, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            if (
                DrawGlyph(
                    e.Graphics,
                    GlyphCheck,
                    CenterVertically(e.ImageRectangle, e.Item),
                    ItemColor(e.Item)
                )
            )
                return;
            base.OnRenderItemCheck(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (
                e.Item is null
                || !DrawGlyph(
                    e.Graphics,
                    GlyphChevronRight,
                    CenterVertically(e.ArrowRectangle, e.Item),
                    ItemColor(e.Item)
                )
            )
            {
                e.ArrowColor = e.Item is null ? Fore : ItemColor(e.Item);
                base.OnRenderArrow(e);
            }
        }

        private static Rectangle CenterVertically(Rectangle rect, ToolStripItem item) =>
            new(rect.X, 0, rect.Width, item.Height);

        private Color ItemColor(ToolStripItem item) => item.Enabled ? item.ForeColor : Disabled;

        private bool DrawGlyph(Graphics g, string glyph, Rectangle rect, Color color)
        {
            if (GlyphFontName is null)
                return false;
            GlyphFont ??= new Font(GlyphFontName, 8f);
            TextRenderer.DrawText(
                g,
                glyph,
                GlyphFont,
                rect,
                color,
                TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.NoClipping
                    | TextFormatFlags.NoPadding
            );
            return true;
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
