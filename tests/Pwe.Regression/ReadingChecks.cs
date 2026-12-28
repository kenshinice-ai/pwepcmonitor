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
        ProcessorClock(check);
        CoreClocks(check);
        GraphicsPower(check);
        BoardTemperatures(check);
        OverallState(check);
        Fans(check);
        Report(check);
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

    // C3: the bus and the time-weighted clocks are not cores.
    private static void ProcessorClock(Action<bool, string> check)
    {
        var idle = Read(Ryzen()).CpuClockMhz;
        check(Near(idle, 4000), $"Idle Ryzen at 4000 MHz reads {idle:0} MHz");
        var intel = Read(Intel(45)).CpuClockMhz;
        check(Near(intel, 4000), $"Intel at 4000 MHz reads {intel:0} MHz");
        check(Read(Device("Cpu", "One core", new SensorChannel("Clock", "CPU Core", 3000), new SensorChannel("Clock", "Bus Speed", 100))).CpuClockMhz == 3000, "Single-core clock");
        check(Read(Device("Cpu", "Bus only", new SensorChannel("Clock", "Bus Speed", 100))).CpuClockMhz is null, "A bus clock alone is not a processor clock");
    }

    // C16: core 12 is not core 1.
    private static void CoreClocks(Action<bool, string> check)
    {
        var cores = Read(Ryzen(cores: 12, step: 1)).Cores;
        var wrong = cores.Where(core => core.ClockMhz != 4000 + int.Parse(core.Name.Split('#', ' ')[3])).Select(core => $"{core.Name}={core.ClockMhz}").ToArray();
        check(cores.Count == 24 && wrong.Length == 0, $"Every thread shows its own core's clock {string.Join(", ", wrong)}");
        // On hybrid Intel processors the loads count all cores and the clocks count each kind.
        var hybrid = Read(Device("Cpu", "Intel hybrid",
            new("Clock", "Bus Speed", 100), new("Clock", "P-Core #1", 4700), new("Clock", "P-Core #2", 4701), new("Clock", "E-Core #1", 3500),
            new("Load", "CPU Core #1 Thread #1", 1), new("Load", "CPU Core #1 Thread #2", 1), new("Load", "CPU Core #2 Thread #1", 1), new("Load", "CPU Core #3", 1))).Cores;
        check(hybrid.Select(core => core.ClockMhz).SequenceEqual(new double?[] { 4700, 4700, 4701, 3500 }), "P-cores and E-cores get their own clock");
        check(Read(Device("Cpu", "Partial", new("Clock", "P-Core #1", 4700), new("Load", "CPU Core #1", 1), new("Load", "CPU Core #2", 1))).Cores.All(core => core.ClockMhz is null),
            "Clocks that cannot be matched are left out");
    }

    // C4: a card's total already contains its chip.
    private static void GraphicsPower(Action<bool, string> check)
    {
        var arc = Device("GpuIntel", "Intel Arc A770", new("Power", "GPU Package", 120), new("Power", "GPU Total", 150));
        var nvidia = Device("GpuNvidia", "NVIDIA GeForce RTX 3070", new SensorChannel("Power", "GPU Package", 80));
        check(Read(arc).GpuPowerWatts == 150, $"Arc draws 150 W and reads {Read(arc).GpuPowerWatts} W");
        check(Read(arc, nvidia).GpuPowerWatts == 230, "Two cards still add up");
        var reversed = arc with { Channels = arc.Channels.Reverse().ToArray() };
        check(Read(reversed).GpuPowerWatts == 150, "The order of the channels does not matter");
    }

    // C5: a header with nothing on it can read anything.
    private static void BoardTemperatures(Action<bool, string> check)
    {
        var board = Device("SuperIO", "Nuvoton NCT6798D",
            new("Temperature", "CPU Package", 40), new("Temperature", "CPU", 41), new("Temperature", "Motherboard", 36),
            new("Temperature", "Auxiliary", 112), new("Temperature", "PCH", 52));
        var read = Read(Intel(45), board);
        var health = new SystemSnapshot { CpuTemperatureMax = read.CpuTemperatureMax, MotherboardTemperature = read.MotherboardTemperature }.OverallHealth;
        check(health == HealthState.Calm, $"An empty header at 112 °C does not make the PC {health}");
        check(read.CpuTemperatureMax == 45, "The board's sensors stay out of the processor's");
        check(read.MotherboardTemperature == 36, $"The board card shows the board, {read.MotherboardTemperature} °C");
        check(Read(Device("Cpu", "No sensor"), board).CpuTemperature == 40, "Without its own sensor the processor falls back to the board's");
        check(read.Sensors.Any(item => item.Value == 112), "The odd reading stays in All Sensors");
        var plain = Device("SuperIO", "ITE IT8688E", new("Temperature", "Temperature #1", 30), new("Temperature", "Temperature #2", 34), new("Temperature", "Temperature #3", 110));
        check(Read(plain).MotherboardTemperature == 34, "Unnamed board sensors use the middle one");
    }

    // U2: a full drive is not a hot PC, and a warm one says what is warm.
    private static void OverallState(Action<bool, string> check)
    {
        var full = new SystemSnapshot { CpuTemperatureMax = 45, DiskTotal = 100, DiskFree = 4, MemoryTotal = 100, MemoryAvailable = 5 };
        check(full.OverallHealth == HealthState.Calm && full.OverallCause == "", "A full drive and busy memory stay calm");
        check(full.DiskHealth == HealthState.Hot && full.MemoryHealth == HealthState.Hot, "Their own cards still warn");
        var warm = new SystemSnapshot { CpuTemperatureMax = 82, GpuTemperature = 60 };
        check(warm.OverallHealth == HealthState.Warm && warm.OverallCause == "CPU 82°", "Warm names the processor");
        var hot = new SystemSnapshot { CpuTemperature = 70, GpuTemperature = 95 };
        check(hot.OverallHealth == HealthState.Hot && hot.OverallCause == "GPU 95°", "Hot names the graphics card");
    }

    // U11: six connectors, two in use, and two graphics cards of one model.
    private static void Fans(Action<bool, string> check)
    {
        HardwareDevice Board(double third) => new("SuperIO", "Nuvoton NCT6798D", "/lpc/nct6798d", Enumerable.Range(1, 6)
            .Select(i => new SensorChannel("Fan", $"Fan #{i}", i == 1 ? 900 : i == 3 ? third : 0)).ToArray());
        HardwareDevice Card(int i, double rpm) => new("GpuNvidia", "RTX 4080", $"/gpu-nvidia/{i}", [new SensorChannel("Fan", "GPU Fan", rpm)]);

        var headers = new FanHeaders();
        var all = SensorSummary.Summarize([Board(0), Card(0, 0)]).Fans;
        check(all.Select(fan => fan.Name).Distinct().Count() == all.Count && all.All(fan => !fan.Name.Contains("Nuvoton")), "Every fan has its own short name");
        check(headers.InUse(all).Select(fan => fan.Name).SequenceEqual(["Fan #1", "GPU Fan"]), "Empty connectors go, a resting graphics card stays");
        check(headers.InUse(SensorSummary.Summarize([Board(700)]).Fans).Count == 2, "A connector appears when its fan turns");
        check(headers.InUse(SensorSummary.Summarize([Board(0)]).Fans).Count == 2, "It stays when the fan stops again");
        check(SensorSummary.Summarize([Card(0, 1200), Card(1, 1500)]).Fans.Select(fan => fan.Name).SequenceEqual(["RTX 4080 · GPU Fan", "RTX 4080 · GPU Fan (2)"]), "Two cards of one model keep both fans");
    }

    // U13: what people paste in public must not say who they are.
    private static void Report(Action<bool, string> check)
    {
        var read = Read(Ryzen(), Device("Network", "Lee's office VPN", new SensorChannel("Throughput", "Upload Speed", 10)),
            Device("Storage", "Samsung SSD 990 PRO", new SensorChannel("Temperature", "Composite", 44)));
        var snapshot = new SystemSnapshot
        {
            MachineName = "LEE-DESKTOP", ProcessorName = "AMD Ryzen 9 5900HX", DiskName = "C: · Lee private", IpAddress = "192.168.1.23",
            NetworkName = "Lee's office VPN", Processes = [new ProcessReading("secret-tool", 1, 1)], Sensors = read.Sensors
        };
        var text = DiagnosticsReport.Build(snapshot, ["Something about LEE-DESKTOP"], "0.9.0", "Windows 11", false, true, "sample 45 ms", "LEE-DESKTOP", "leeuser");
        foreach (var part in new[] { "LEE-DESKTOP", "leeuser", "192.168", "VPN", "private", "secret-tool" })
            check(!text.Contains(part, StringComparison.OrdinalIgnoreCase), $"The copied diagnostics leave out {part}");
        check(text.Contains("Storage | Samsung SSD 990 PRO | Temperature | Composite | 44 °C") && text.Contains("PawnIO: installed"), "They list every channel with its device");
    }
}
