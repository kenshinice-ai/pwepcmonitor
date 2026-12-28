namespace Pwe.PcMonitor.Services;

/// <summary>Where the dashboard opens, in screen pixels.</summary>
internal readonly record struct PixelRect(int Left, int Top, int Width, int Height);

internal static class PopoverRules
{
    private const double Width = 420;
    private const double Height = 860;
    private const double Margin = 13;

    /// <summary>
    /// The corner of the work area next to the notification area. On a small screen or at a large
    /// scale the window gets shorter and scrolls: its title bar never leaves the screen.
    /// </summary>
    public static PixelRect Place(PixelRect workArea, double scale)
    {
        var margin = (int)Math.Round(Margin * scale);
        var width = Math.Min((int)Math.Round(Width * scale), workArea.Width);
        var height = Math.Min((int)Math.Round(Height * scale), workArea.Height - margin * 2);
        return new(
            Math.Max(workArea.Left, workArea.Left + workArea.Width - width - margin),
            workArea.Top + workArea.Height - height - margin,
            width,
            height);
    }
}
