using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

/// <summary>
/// The interface text in English or Simplified Chinese. The English sentence in the code is the key, and
/// Resources/zh-Hans.json holds the Chinese for it. A sentence without a translation appears in English;
/// tests/Pwe.Regression/LanguageChecks.cs fails when one is missing.
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    private static readonly Lazy<Dictionary<string, string>> Chinese = new(Load);
    [ThreadStatic] private static bool _inEnglish;

    public static Localizer Current { get; } = new();

    private Localizer() => IsChinese = Wants(LanguagePreference.System, CultureInfo.CurrentUICulture.Name);

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsChinese { get; private set; }

    /// <summary>For Windows, so that shared characters get their Chinese shapes.</summary>
    public string Tag => IsChinese ? "zh-CN" : "en-US";

    public void Apply(LanguagePreference preference)
    {
        var chinese = Wants(preference, CultureInfo.CurrentUICulture.Name);
        if (chinese == IsChinese) return;
        IsChinese = chinese;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    internal static bool Wants(LanguagePreference preference, string system) => preference switch
    {
        LanguagePreference.Chinese => true,
        LanguagePreference.English => false,
        _ => system.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
    };

    public static string T(string text) =>
        Current.IsChinese && !_inEnglish && Chinese.Value.TryGetValue(text, out var translated) ? translated : text;

    public static string T(string text, params object?[] values) => string.Format(CultureInfo.CurrentCulture, T(text), values);

    /// <summary>
    /// A status line from the sampler: parts with " · " between them, some of them names. The sampler
    /// keeps them in English, because the app also reads them.
    /// </summary>
    public static string Status(string status) => string.Join(" · ", status.Split(" · ").Select(part =>
        part.EndsWith(" readings", StringComparison.Ordinal) && int.TryParse(part[..^9], out var count) ? T("{0} readings", count) : T(part)));

    /// <summary>For a report that goes to the developers.</summary>
    public static TResult InEnglish<TResult>(Func<TResult> build)
    {
        _inEnglish = true;
        try { return build(); }
        finally { _inEnglish = false; }
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            using var stream = typeof(Localizer).Assembly.GetManifestResourceStream("zh-Hans.json");
            return stream is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("The Chinese text could not be read; using English", exception);
            return [];
        }
    }
}
