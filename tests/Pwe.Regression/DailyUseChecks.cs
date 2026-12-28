using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;

/// <summary>Rules behind the window, the settings, the network and the battery. No Windows needed.</summary>
internal static class DailyUseChecks
{
    public static void Run(Action<bool, string> check)
    {
        Log(check);
        Settings(check);
        Network(check);
        Battery(check);
        Age(check);
        Popover(check);
        Startup(check);
        OwnCost(check);
        Processes(check);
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

    // C11: "unknown" is 255, and used to read as 100% and charging.
    private static void Battery(Action<bool, string> check)
    {
        check(BatteryStatus.Read(255, 255, 255) == new BatteryStatus(true, null, false, false), "An unknown battery has no percentage and is not charging");
        check(!BatteryStatus.Read(1, 128, 255).Present, "A desktop PC has no battery");
        check(BatteryStatus.Read(0, 4, 0) == new BatteryStatus(true, 0, false, false), "An empty battery is 0%");
        check(BatteryStatus.Read(1, 9, 100) == new BatteryStatus(true, 100, true, true), "A full battery on power is 100% and charging");
        check(BatteryStatus.Read(1, 0, 60) == new BatteryStatus(true, 60, false, true), "On power without charging says so");
    }

    // C12: the log of a crash outlives the next start.
    private static void Log(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("pwe-logs-").FullName;
        AppDiagnostics.TestFolder = folder;
        AppDiagnostics.Write("crashed here");
        AppDiagnostics.StartNewLog();
        AppDiagnostics.Write("started again");
        check(File.ReadAllText(Path.Combine(folder, "previous.log")).Contains("crashed here"), "The last log is kept");
        check(!File.ReadAllText(Path.Combine(folder, "latest.log")).Contains("crashed here"), "The new log starts empty");
        AppDiagnostics.StartNewLog();
        AppDiagnostics.StartNewLog();
        check(File.ReadAllText(Path.Combine(folder, "previous.log")).Contains("started again"), "Without a new log the last one stays");
        AppDiagnostics.TestFolder = null;
        Directory.Delete(folder, recursive: true);
    }

    // C8: a driver that hangs must not leave old numbers looking new.
    private static void Age(Action<bool, string> check)
    {
        var at = new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
        check(!SampleAge.IsStale(at, at.AddSeconds(4), 1), "One slow reading is not old");
        check(SampleAge.IsStale(at, at.AddSeconds(6), 1), "Readings six seconds old at a one-second pace are old");
        check(!SampleAge.IsStale(at, at.AddSeconds(14), 5) && SampleAge.IsStale(at, at.AddSeconds(16), 5), "At a five-second pace it takes three missed readings");
        check(!SampleAge.IsStale(null, at, 1), "Before the first reading nothing is old");
        check(SampleAge.Text(at, at.AddSeconds(14)) == "14 s" && SampleAge.Text(at, at.AddMinutes(7)) == "7 min", "The age reads as seconds, then minutes");
    }

    // U12: 1080p at 100% to 200%, with a 48-unit taskbar.
    private static void Popover(Action<bool, string> check)
    {
        foreach (var scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
        {
            var area = new PixelRect(0, 0, 1920, 1080 - (int)(48 * scale));
            var place = PopoverRules.Place(area, scale);
            check(place.Top >= 0 && place.Top + place.Height <= area.Height && place.Left + place.Width <= area.Width, $"The whole dashboard is on a 1080p screen at {scale:0%}");
        }
        // U6: the second click on the icon closes the dashboard.
        check(PopoverRules.PressCloses(true, null, 1000), "Pressing the icon with the dashboard open closes it");
        check(PopoverRules.PressCloses(false, 900, 1000), "The same press took the focus first, and still closes it");
        check(!PopoverRules.PressCloses(false, 100, 1000) && !PopoverRules.PressCloses(false, null, 1000), "A dashboard closed earlier opens again");
        check(PopoverRules.Place(new PixelRect(0, 0, 2560, 1392), 1) == new PixelRect(2127, 519, 420, 860), "A large screen keeps the full height");
        check(PopoverRules.Place(new PixelRect(-1920, 0, 1920, 1040), 1).Left == -433, "It opens on the screen to the left when that is where the icon is");
    }

    // U15: Task Manager's switch counts too.
    private static void Startup(Action<bool, string> check)
    {
        const string entry = "\"C:\\PwePcMonitor.exe\" --background";
        check(StartupService.StateOf(entry, null) == StartupState.On, "An entry without a note from Windows is on");
        check(StartupService.StateOf(entry, [2, 0, 0, 0]) == StartupState.On && StartupService.StateOf(entry, [6, 0]) == StartupState.On, "Allowed in Task Manager is on");
        check(StartupService.StateOf(entry, [3, 0, 0, 0]) == StartupState.OffInWindows, "Disabled in Task Manager is off");
        check(StartupService.StateOf(null, [2, 0, 0, 0]) == StartupState.Off, "No entry is off");
    }

    private static void OwnCost(Action<bool, string> check)
    {
        var at = new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
        var meter = new SelfMeter();
        meter.Record(40, at, TimeSpan.Zero, 100 << 20, 8);
        check(meter.Record(60, at.AddMinutes(5), TimeSpan.FromSeconds(12), 100 << 20, 8) is null, "The cost is logged once in ten minutes");
        check(meter.Summary == "sample 50 ms on average, 60 ms at most · 0.50% of the processor · 100 MB · over 5.0 min", $"Twelve seconds of one core in five minutes on eight is half a percent ({meter.Summary})");
        check(meter.Record(50, at.AddMinutes(10), TimeSpan.FromSeconds(12), 100 << 20, 8) is not null, "Then the line goes to the log");
    }

    private static void Processes(Action<bool, string> check)
    {
        var at = new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
        var second = TimeSpan.TicksPerSecond;
        var table = new ProcessTable();
        check(table.Busiest([new(10, 1, "big", 5 * second, 900), new(20, 1, "busy", 0, 100)], at, 4)[0] is { Name: "big", CpuPercent: 0 }, "The first look knows no load yet");
        var next = table.Busiest([new(10, 1, "big", 5 * second, 900), new(20, 1, "busy", 4 * second, 100)], at.AddSeconds(2), 4);
        check(next[0] is { Name: "busy", CpuPercent: 50 }, "Four seconds of work in two seconds on four threads is 50%");
        next = table.Busiest([new(20, 2, "newcomer", 9 * second, 100)], at.AddSeconds(4), 4);
        check(next[0].CpuPercent == 0, "A new process with an old number starts at zero");
    }
}
