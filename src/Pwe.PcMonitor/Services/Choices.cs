using Pwe.PcMonitor.Models;
using static Pwe.PcMonitor.Services.Localizer;

namespace Pwe.PcMonitor.Services;

/// <summary>What the choices in the menus are called.</summary>
internal static class Choices
{
    /// <summary>In both languages, for somebody who cannot read the current one.</summary>
    public const string LanguageTitle = "Language · 语言";

    public static string Name(ThemePreference theme) => theme switch
    {
        ThemePreference.Dark => T("Dark"),
        ThemePreference.Light => T("Light"),
        _ => T("System")
    };

    public static string Name(LanguagePreference language) => language switch
    {
        LanguagePreference.English => "English",
        LanguagePreference.Chinese => "简体中文",
        _ => T("System")
    };
}
