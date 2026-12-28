using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Pwe.PcMonitor.Services;

/// <summary>
/// Paints the tray menu in the PWE palette. Windows Forms takes its text, arrow and check colours from
/// the light system palette, which leaves dark text on the dark menu, so all three are set here. In high
/// contrast the system draws everything.
/// </summary>
internal sealed class TrayMenuRenderer() : ToolStripProfessionalRenderer(new MenuColors())
{
    private static bool Custom => !SystemInformation.HighContrast;

    internal static Color TextColor(bool enabled) => ThemeManager.IsDark
        ? enabled ? Color.FromArgb(247, 245, 242) : Color.FromArgb(171, 183, 201)
        : enabled ? Color.FromArgb(14, 23, 41) : Color.FromArgb(83, 97, 116);

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (Custom)
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, TextColor(e.Item.Enabled), e.TextFormat);
        else base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        if (Custom) e.ArrowColor = TextColor(e.Item?.Enabled ?? true);
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (!Custom) { base.OnRenderItemCheck(e); return; }
        var box = e.ImageRectangle;
        var size = Math.Min(box.Width, box.Height) * 0.6f;
        var left = box.Left + (box.Width - size) / 2;
        var top = box.Top + (box.Height - size) / 2;
        using var pen = new Pen(TextColor(e.Item.Enabled), Math.Max(1.6f, size / 6)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var smoothing = e.Graphics.SmoothingMode;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawLines(pen, [new PointF(left, top + size * 0.55f), new PointF(left + size * 0.38f, top + size * 0.9f), new PointF(left + size, top + size * 0.1f)]);
        e.Graphics.SmoothingMode = smoothing;
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        private static Color Background => ThemeManager.IsDark ? Color.FromArgb(21, 34, 57) : Color.White;
        private static Color Hover => ThemeManager.IsDark ? Color.FromArgb(44, 58, 81) : Color.FromArgb(237, 234, 228);
        private static Color Border => ThemeManager.IsDark ? Color.FromArgb(38, 52, 75) : Color.FromArgb(227, 223, 216);

        public override Color ToolStripDropDownBackground => Background;
        public override Color ImageMarginGradientBegin => Background;
        public override Color ImageMarginGradientMiddle => Background;
        public override Color ImageMarginGradientEnd => Background;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Border;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
    }
}
