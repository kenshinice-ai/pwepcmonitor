using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;

/// <summary>
/// Made-up PCs with the channel names LibreHardwareMonitor 0.9.6 uses. The numbers are simulated; a
/// report from a real PC is worth more and belongs here as soon as there is one.
/// </summary>
internal static class ReadingChecks
{
    public static void Run(Action<bool, string> check)
    {
        BasicReadings(check);
        IntelTemperature(check);
    }

    private static HardwareMetrics Read(params HardwareDevice[] devices) => SensorSummary.Summarize(devices);

    private static bool Near(double? value, double expected) => value is double v && Math.Abs(v - expected) < 0.01;

    private static HardwareDevice Device(string type, string name, params SensorChannel[] channels) =>
        new(type, name, $"/{type}/{name}", channels);

    /// <summary>Eight P-cores and four E-cores, all at the same temperature.</summary>
    private static HardwareDevice Intel(double temperature, double limit = 100, double clock = 4000)
    {
        var names = Enumerable.Range(1, 8).Select(i => $"P-Core #{i}").Concat(Enumerable.Range(1, 4).Select(i => $"E-Core #{i}")).ToArray();
        return Device("Cpu", "Intel Core i7-12700",
        [
            new("Temperature", "Core Max", temperature),
            new("Temperature", "Core Average", temperature),
            .. names.Select(name => new SensorChannel("Temperature", name, temperature)),
            new("Temperature", "CPU Package", temperature),
            .. names.Select(name => new SensorChannel("Temperature", $"{name} Distance to TjMax", limit - temperature)),
            new("Clock", "Bus Speed", 100),
            .. names.Select(name => new SensorChannel("Clock", name, clock)),
            .. Enumerable.Range(1, 12).Select(i => new SensorChannel("Load", $"CPU Core #{i} Thread #1", 10)),
            new("Load", "CPU Total", 10),
            new("Load", "CPU Core Max", 40),
            new("Power", "CPU Package", 18),
            new("Power", "CPU Cores", 9)
        ]);
    }

    /// <summary>Core n runs at <paramref name="clock"/>; <paramref name="step"/> tells the cores apart.</summary>
    private static HardwareDevice Ryzen(int cores = 8, double clock = 4000, double effective = 80, double step = 0)
    {
        var numbers = Enumerable.Range(1, cores).ToArray();
        return Device("Cpu", "AMD Ryzen 9 5900HX with Radeon Graphics",
        [
            new("Temperature", "Core (Tctl/Tdie)", 55),
            new("Clock", "Bus Speed", 100),
            new("Clock", "Cores (Average)", clock),
            new("Clock", "Cores (Average Effective)", effective),
            .. numbers.Select(i => new SensorChannel("Clock", $"Core #{i}", clock + step * i)),
            .. numbers.Select(i => new SensorChannel("Clock", $"Core #{i} (Effective)", effective)),
            .. numbers.SelectMany(i => new[] { 1, 2 }.Select(t => new SensorChannel("Load", $"CPU Core #{i} Thread #{t}", 10))),
            new("Load", "CPU Total", 10),
            new("Load", "CPU Core Max", 40),
            new("Power", "Package", 20),
            new("Power", "Core #1 (SMU)", 2)
        ]);
    }

    private static void BasicReadings(Action<bool, string> check)
    {
        var ryzen = Read(Ryzen(), Device("GpuNvidia", "NVIDIA GeForce RTX 3070 Laptop GPU",
            new("Temperature", "GPU Core", 48), new("Temperature", "GPU Hot Spot", 60),
            new("Load", "GPU Core", 3), new("Load", "D3D 3D", 7), new("Power", "GPU Package", 14)));
        check(ryzen.CpuTemperature == 55 && ryzen.CpuTemperatureMax == 55, "Ryzen temperature comes from Tctl/Tdie");
        check(ryzen.CpuPowerWatts == 20, "Processor power is the package alone");
        check(ryzen.Cores.Count == 16, "One bar for each thread, none for the summaries");
        check(ryzen.CpuUsage == 10, "Processor load is the total");
        check(ryzen.GpuTemperature == 48 && ryzen.GpuPowerWatts == 14 && ryzen.GpuUsage == 7, "Discrete GPU readings");
        check(ryzen.GpuName == "NVIDIA GeForce RTX 3070 Laptop GPU", "The processor is not a second GPU");

        var locked = Read(Device("Cpu", "Intel Core i7-12700",
            new("Temperature", "CPU Package", 0), new("Power", "CPU Package", 0), new("Load", "CPU Total", 0)));
        check(locked.CpuTemperature is null && locked.CpuTemperatureMax is null && locked.CpuPowerWatts is null,
            "Registers that read back zero are missing, not cold");
        check(locked.CpuUsage == 0, "A real idle load of zero is kept");
        check(Read().CpuUsage is null && Read().Sensors.Count == 0, "No hardware, no readings");
    }

    // C1: "Distance to TjMax" is typed as a temperature but counts down to the limit.
    private static void IntelTemperature(Action<bool, string> check)
    {
        foreach (var (real, limit) in new[] { (32d, 100d), (45d, 100d), (90d, 100d), (28d, 105d) })
        {
            var intel = Read(Intel(real, limit));
            check(intel.CpuTemperatureMax == real && intel.CpuTemperature == real, $"Intel at {real} °C reads {intel.CpuTemperatureMax} °C (limit {limit})");
        }
        check(Read(Intel(32)).Sensors.Any(item => item.Name.EndsWith("Distance to TjMax")), "The distance stays in All Sensors");
    }
}
