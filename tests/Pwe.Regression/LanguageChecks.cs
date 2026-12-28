using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;

/// <summary>U10: reads the source, so a new sentence without Chinese fails here and not on somebody's screen.</summary>
internal static class LanguageChecks
{
    public static void Run(Action<bool, string> check, [CallerFilePath] string here = "")
    {
        var app = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/Pwe.PcMonitor"));
        var chinese = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(app, "Resources/zh-Hans.json")))!;
        var files = Directory.GetFiles(app, "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".cs") || path.EndsWith(".xaml"))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToDictionary(path => Path.GetFileName(path) + path.GetHashCode(), File.ReadAllText);
        var code = string.Join("\n", files.Where(file => file.Key.Contains(".cs")).Select(file => file.Value));
        var xaml = string.Join("\n", files.Where(file => !file.Key.Contains(".cs")).Select(file => file.Value));

        var used = Regex.Matches(code, """(?<!\w)T\("((?:\\.|[^"\\])*)"[,)]""").Select(match => Regex.Unescape(match.Groups[1].Value))
            .Concat(Regex.Matches(xaml, @"\{controls:T '([^']*)'\}").Select(match => match.Groups[1].Value)).ToHashSet();
        var missing = used.Where(text => !chinese.ContainsKey(text)).ToArray();
        check(used.Count > 100 && missing.Length == 0, $"Every sentence has a Chinese one ({used.Count} checked; missing: {string.Join(" | ", missing)})");

        var status = Regex.Matches(files.Single(file => file.Key.StartsWith("SystemSampler.cs")).Value + files.Single(file => file.Key.StartsWith("SensorSummary.cs")).Value,
                """(?:_hardwareStatus = |SensorStatus = |return |\? |: |MissingChannelHint = )\$?"([^"{]{8,})""")
            .SelectMany(match => match.Groups[1].Value.Split(" · ")).Select(part => part.Trim()).Where(part => part.Length > 8 && part.Contains(' ')).Distinct().ToArray();
        missing = status.Where(text => !chinese.ContainsKey(text) && !chinese.Keys.Any(key => key.StartsWith(text + " ") || text == "CPU/GPU temperatures")).ToArray();
        check(status.Length > 10 && missing.Length == 0, $"Every status part has a Chinese one ({status.Length} checked; missing: {string.Join(" | ", missing)})");

        var odd = chinese.Where(pair => !Holes(pair.Key).SetEquals(Holes(pair.Value))).Select(pair => pair.Key).ToArray();
        check(odd.Length == 0, $"The Chinese keeps every value of the English ({string.Join(" | ", odd)})");

        // Names and units are the same in both languages.
        var bare = Regex.Matches(xaml, """(?<!\w)(?:Text|Content|ToolTip|Header|AutomationProperties\.Name)="([^"{]*[A-Za-z]{3}[^"{]*)["]""")
            .Select(match => match.Groups[1].Value).Where(text => text is not ("CPU" or "GPU" or "PWE wing mark") && !text.StartsWith("PWE") && !text.StartsWith("&#x")).ToArray();
        check(bare.Length == 0, $"No sentence in the windows is fixed to English ({string.Join(" | ", bare)})");

        check(Localizer.Wants(LanguagePreference.System, "zh-CN") && !Localizer.Wants(LanguagePreference.System, "en-AU"), "The language follows Windows");
        check(Localizer.Wants(LanguagePreference.Chinese, "en-AU") && !Localizer.Wants(LanguagePreference.English, "zh-CN"), "A choice in the menu wins");
    }

    private static HashSet<string> Holes(string text) => Regex.Matches(text, @"\{\d[^}]*\}").Select(match => match.Value).ToHashSet();
}
