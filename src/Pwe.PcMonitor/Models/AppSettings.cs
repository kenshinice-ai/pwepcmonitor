namespace Pwe.PcMonitor.Models;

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
    public bool ShowAllSensors { get; init; }
    public bool ShowFloatingWidget { get; init; }

    /// <summary>Where the widget was last dropped: its right edge and top, in screen pixels.</summary>
    public int? WidgetRight { get; init; }
    public int? WidgetTop { get; init; }
}
