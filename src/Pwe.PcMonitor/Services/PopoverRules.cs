namespace Pwe.PcMonitor.Services;

/// <summary>Where the dashboard opens, in screen pixels.</summary>
internal readonly record struct PixelRect(int Left, int Top, int Width, int Height);

internal static class PopoverRules
{
    private const double Width = 420;
    private const double Height = 860;
    private const double Margin = 13;
    private const long SameClickMilliseconds = 500;

    /// <summary>
    /// Pressing the icon takes the focus from the dashboard, which closes it before the click arrives.
    /// So the press decides: a dashboard that was open a moment ago is what the person wants closed.
    /// </summary>
    public static bool PressCloses(bool isVisible, long? dismissedAt, long now) =>
        isVisible || (dismissedAt is { } at && now - at is >= 0 and < SameClickMilliseconds);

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
