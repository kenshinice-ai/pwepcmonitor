using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;

/// <summary>Rules behind the window, the settings, the network and the battery. No Windows needed.</summary>
internal static class DailyUseChecks
{
    public static void Run(Action<bool, string> check)
    {
        Settings(check);
        Network(check);
    }

    // C7: whatever the file holds, the monitor starts and keeps sampling.
    private static void Settings(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("pwe-settings-").FullName;
        var file = Path.Combine(folder, "settings.json");
        var service = new AppSettingsService(folder);
        AppSettings From(string text) { File.WriteAllText(file, text); return service.Load(); }

        check(From("""{ "RefreshSeconds": -5, "ShowAllSensors": true }""") is { RefreshSeconds: 2, ShowAllSensors: true }, "A negative interval goes back to 2 seconds and the rest stays");
        check(From("""{ "RefreshSeconds": 0 }""").RefreshSeconds == 2, "An interval of zero goes back to 2 seconds");
        check(From("""{ "RefreshSeconds": 1E300 }""").RefreshSeconds == 2, "An endless interval goes back to 2 seconds");
        check(From("""{ "Theme": 42 }""").Theme == ThemePreference.System, "An unknown theme follows the system");
        check(From("""{ "RefreshSec""") == new AppSettings(), "Half a file gives the defaults");
        service.Save(new AppSettings { RefreshSeconds = 5 });
        check(service.Load().RefreshSeconds == 5 && Directory.GetFiles(folder).Length == 1, "Saving replaces the file and leaves nothing behind");
        Directory.Delete(folder, recursive: true);
    }

    // C6: a virtual switch that came up first must not keep the card for itself.
    private static void Network(Action<bool, string> check)
    {
        check(AdapterChoice.Pick([("virtual", false)], null) == "virtual", "The only adapter is shown");
        check(AdapterChoice.Pick([("virtual", false), ("wifi", true)], "virtual") == "wifi", "An adapter with a gateway takes over");
        check(AdapterChoice.Pick([("a-lan", true), ("wifi", true)], "wifi") == "wifi", "Two good adapters do not take turns");
        check(AdapterChoice.Pick([("virtual", false)], "wifi") == "virtual", "A lost adapter is let go");
        check(AdapterChoice.Pick([], "wifi") is null, "No adapter at all is no adapter");
    }
}
