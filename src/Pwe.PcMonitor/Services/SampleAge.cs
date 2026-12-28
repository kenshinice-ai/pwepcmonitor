namespace Pwe.PcMonitor.Services;

/// <summary>Old numbers look exactly like new ones, so the app says when they are old.</summary>
internal static class SampleAge
{
    /// <summary>Three missed readings, and never less than five seconds: a busy PC may skip a beat.</summary>
    public static bool IsStale(DateTimeOffset? taken, DateTimeOffset now, double refreshSeconds) =>
        taken is { } at && (now - at).TotalSeconds > Math.Max(5, refreshSeconds * 3);

    public static string Text(DateTimeOffset taken, DateTimeOffset now)
    {
        var age = now - taken;
        return age.TotalMinutes >= 2 ? Localizer.T("{0} min", (int)age.TotalMinutes) : Localizer.T("{0} s", (int)age.TotalSeconds);
    }
}
