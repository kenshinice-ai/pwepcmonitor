namespace Pwe.PcMonitor.Models;

public enum LanguagePreference
{
    System,
    English,
    Chinese
}

public enum ThemePreference
{
    System,
    Dark,
    Light
}

public sealed record AppSettings
{
    public double RefreshSeconds { get; init; } = 2;
    public ThemePreference Theme { get; init; } = ThemePreference.System;
    public LanguagePreference Language { get; init; } = LanguagePreference.System;
    public bool ShowAllSensors { get; init; }
    public bool ShowFloatingWidget { get; init; }

    /// <summary>Where the widget was last dropped: its right edge and top, in screen pixels.</summary>
    public int? WidgetRight { get; init; }
    public int? WidgetTop { get; init; }

    /// <summary>The one-time note that the app keeps running in the notification area has been shown.</summary>
    public bool TrayHintShown { get; init; }

    public static bool IsRefreshChoice(double seconds) => seconds is 1 or 2 or 3 or 5;

    /// <summary>
    /// The file is plain text and may hold anything. An interval of zero or less would stop the
    /// sampling for good, so an impossible value goes back to its default and the rest stays.
    /// </summary>
    public AppSettings Checked() => this with
    {
        RefreshSeconds = IsRefreshChoice(RefreshSeconds) ? RefreshSeconds : 2,
        Theme = Enum.IsDefined(Theme) ? Theme : ThemePreference.System,
        Language = Enum.IsDefined(Language) ? Language : LanguagePreference.System
    };
}
