using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

/// <summary>One channel as the hardware library reports it. A null value is a channel without a reading.</summary>
internal readonly record struct SensorChannel(string Type, string Name, double? Value);

/// <summary>One device with its channels, detached from the hardware library so that tests can make one up.</summary>
internal sealed record HardwareDevice(string Type, string Name, string Id, IReadOnlyList<SensorChannel> Channels);

internal sealed record HardwareMetrics
{
    /// <summary>False while the hardware layer is still opening.</summary>
    public bool IsReady { get; init; }
    public string? ProcessorName { get; init; }
    public string? GpuName { get; init; }
    public double? CpuUsage { get; init; }
    public double? CpuClockMhz { get; init; }
    public double? CpuTemperature { get; init; }
    public double? CpuTemperatureMax { get; init; }
    public double? CpuPowerWatts { get; init; }
    public double? GpuUsage { get; init; }
    public double? GpuClockMhz { get; init; }
    public double? GpuTemperature { get; init; }
    public string GpuTemperatureSource { get; init; } = "GPU provider not detected";
    /// <summary>The driver backend alone, without the note about several GPUs.</summary>
    public string GpuProvider { get; init; } = "GPU provider not detected";
    public bool GpuVendorRecognized { get; init; }
    public double? GpuPowerWatts { get; init; }
    public double? MotherboardTemperature { get; init; }
    public string TemperatureStatus { get; init; } = "Temperature channels unavailable";
    public IReadOnlyList<CoreReading> Cores { get; init; } = [];
    public IReadOnlyList<FanReading> Fans { get; init; } = [];
    public IReadOnlyList<SensorReading> Sensors { get; init; } = [];
}

/// <summary>
/// Turns the few hundred channels of a PC into the dozen numbers the dashboard shows. It reads no
/// hardware, so every rule here has a check in tests/Pwe.Regression/ReadingChecks.cs.
/// </summary>
internal static class SensorSummary
{
    public static HardwareMetrics Summarize(IReadOnlyList<HardwareDevice> devices)
    {
        var sensors = new List<SensorReading>();
        var fans = new Dictionary<string, (HardwareDevice Device, FanReading Reading)>(StringComparer.OrdinalIgnoreCase);
        var cores = new List<CoreReading>();
        var cpuTemps = new List<double>();
        var boardCpuTemps = new List<double>();
        var cpuClocks = new List<double>();
        var cpuPowers = new List<double>();
        var gpuTemperatureReadings = new List<GpuTemperatureReading>();
        var gpuVendors = new HashSet<GpuVendor>();
        var gpuPowers = new List<double>();
        var gpuLoads = new List<double>();
        var gpuClocks = new List<double>();
        var motherboardTemps = new List<(string Name, double Value)>();
        double? cpuTotal = null;
        string? processorName = null;
        string? gpuName = null;

        foreach (var device in devices)
        {
            var isCpu = IsCpu(device);
            var isGpu = IsGpu(device);
            if (isGpu && CardPower(device) is double cardPower) gpuPowers.Add(cardPower);
            var vendor = isGpu ? GpuTemperatureProvider.Detect(device.Type, device.Name) : GpuVendor.Unknown;
            if (isCpu) processorName ??= device.Name;
            if (isGpu)
            {
                gpuName ??= device.Name;
                if (vendor != GpuVendor.Unknown) gpuVendors.Add(vendor);
            }

            foreach (var channel in device.Channels)
            {
                if (channel.Value is not double value || !double.IsFinite(value)) continue;
                var type = channel.Type;
                var name = channel.Name;
                sensors.Add(new SensorReading(device.Name, name, type, value, UnitFor(type)) { DeviceType = device.Type });
                if (type == "Temperature" && value is <= -20 or >= 150) continue;
                // Without administrator access the processor's registers read back as zero. A
                // running CPU is never at 0 °C or 0 W, so that is a missing channel, not a value.
                if (isCpu && type is "Temperature" or "Power" && value <= 0) continue;

                if (type == "Fan")
                {
                    fans[$"{device.Id}/{name}"] = (device, new FanReading(name, value));
                }
                else if (type is "Control" or "Level" && IsFanControlName(name))
                {
                    fans.TryAdd($"{device.Id}/{name}", (device, new FanReading(name, null, value)));
                }
                else if (type == "Temperature")
                {
                    // "Distance to TjMax" counts down to the limit: the cooler the core, the higher it reads.
                    if (isCpu && !Has(name, "Distance to TjMax")) cpuTemps.Add(value);
                    else if (IsCpuTemperatureSensor(device, name)) boardCpuTemps.Add(value);
                    else if (IsMotherboard(device)) motherboardTemps.Add((name, value));
                    if (isGpu || GpuTemperatureProvider.IsTemperatureSensor(device.Type, device.Name, name))
                        gpuTemperatureReadings.Add(new(vendor, device.Name, name, value, device.Id));
                }
                else if (isCpu && type == "Clock" && value > 0 && IsCoreClock(name))
                {
                    cpuClocks.Add(value);
                }
                else if (isCpu && type == "Power" && Has(name, "Package"))
                {
                    cpuPowers.Add(value);
                }
                else if (isCpu && type == "Load")
                {
                    if (Has(name, "Total")) cpuTotal = value;
                    // "CPU Core Max" is a summary of the others, not one more core.
                    else if (Has(name, "Core") && !Has(name, "Max"))
                        cores.Add(new CoreReading(name, value, CoreClock(device.Channels, name)));
                }
                else if (isGpu && type == "Load" && (Has(name, "Core") || Has(name, "D3D")))
                {
                    gpuLoads.Add(value);
                }
                else if (isGpu && type == "Clock" && Has(name, "Core"))
                {
                    gpuClocks.Add(value);
                }
            }
        }

        if (cores.Count == 0 && cpuTotal is not null)
            cores.Add(new CoreReading("CPU", cpuTotal.Value, Average(cpuClocks)));

        // The board has a view of the processor too, often a socket or an empty header. It only counts
        // when the processor has no sensor of its own.
        var hasOwnTemperature = cpuTemps.Count > 0;
        if (!hasOwnTemperature) cpuTemps = boardCpuTemps;

        var gpuTemperature = GpuTemperatureProvider.Resolve(gpuTemperatureReadings, gpuVendors);
        var gpuCount = devices.Count(IsGpu);
        return new HardwareMetrics
        {
            ProcessorName = processorName,
            GpuName = gpuCount > 1 ? $"{gpuCount} GPUs · aggregate" : gpuName,
            CpuUsage = cpuTotal,
            CpuClockMhz = Average(cpuClocks),
            CpuTemperature = PackageTemperature(hasOwnTemperature ? devices.Where(IsCpu) : devices) ?? Average(cpuTemps),
            CpuTemperatureMax = Max(cpuTemps),
            CpuPowerWatts = SumOrNull(cpuPowers),
            GpuUsage = Max(gpuLoads),
            GpuClockMhz = Max(gpuClocks),
            GpuTemperature = gpuTemperature.Temperature,
            GpuTemperatureSource = gpuCount > 1
                ? $"{gpuTemperature.Source} · hottest core; load/clock maxima; power total"
                : gpuTemperature.Source,
            GpuProvider = gpuTemperature.Source,
            GpuVendorRecognized = gpuTemperature.HasRecognizedVendor,
            GpuPowerWatts = SumOrNull(gpuPowers),
            MotherboardTemperature = BoardTemperature(motherboardTemps),
            Cores = cores.Take(32).ToArray(),
            Fans = NameFans(fans),
            Sensors = sensors.OrderBy(item => item.Group).ThenBy(item => item.Type).ThenBy(item => item.Name).ToArray()
        };
    }

    private static bool IsCpu(HardwareDevice device) => device.Type.Equals("Cpu", StringComparison.OrdinalIgnoreCase);
    private static bool IsGpu(HardwareDevice device) => GpuTemperatureProvider.IsGpu(device.Type, device.Name);
    private static bool IsMotherboard(HardwareDevice device) =>
        device.Type.Equals("Motherboard", StringComparison.OrdinalIgnoreCase) ||
        device.Type.Equals("SuperIO", StringComparison.OrdinalIgnoreCase) ||
        device.Type.Equals("EmbeddedController", StringComparison.OrdinalIgnoreCase);

    private static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);

    private static bool IsCpuTemperatureSensor(HardwareDevice device, string name)
    {
        if (IsGpu(device) || device.Type.Equals("Storage", StringComparison.OrdinalIgnoreCase) || Has(name, "Distance to TjMax")) return false;
        return Has(name, "CPU") || Has(name, "Package") || Has(name, "Tctl") || Has(name, "Tdie") || Has(name, "Core");
    }

    private static double? PackageTemperature(IEnumerable<HardwareDevice> devices) => devices
        .SelectMany(device => device.Channels.Select(channel => (Device: device, Channel: channel)))
        .FirstOrDefault(item => item.Channel.Type == "Temperature" &&
            item.Channel.Value is > 0 and < 150 &&
            IsCpuTemperatureSensor(item.Device, item.Channel.Name) &&
            (Has(item.Channel.Name, "Package") || Has(item.Channel.Name, "Tctl") || Has(item.Channel.Name, "Tdie") ||
             item.Channel.Name.Equals("CPU Core", StringComparison.OrdinalIgnoreCase)))
        .Channel.Value;

    /// <summary>A core's own clock: not the bus, not the time-weighted clock of a sleeping core, not an average.</summary>
    private static bool IsCoreClock(string name) => Has(name, "Core") && !Has(name, "Effective") && !Has(name, "Average");

    /// <summary>
    /// The sensor the board calls its own. Without such a name, the middle one: a header with nothing
    /// on it may read anything, so neither the highest nor the average can be trusted.
    /// </summary>
    private static double? BoardTemperature(IReadOnlyCollection<(string Name, double Value)> readings)
    {
        foreach (var part in new[] { "Motherboard", "System" })
        {
            var found = readings.Where(item => item.Value > 0 && Has(item.Name, part)).ToArray();
            if (found.Length > 0) return found[0].Value;
        }
        var sorted = readings.Select(item => item.Value).Where(value => value > 0).Order().ToArray();
        return sorted.Length == 0 ? null : sorted[(sorted.Length - 1) / 2];
    }

    /// <summary>The short name where it is the only one, with the device in front where it is not.</summary>
    private static FanReading[] NameFans(IReadOnlyDictionary<string, (HardwareDevice Device, FanReading Reading)> fans) => fans
        .GroupBy(item => item.Value.Reading.Name, StringComparer.OrdinalIgnoreCase)
        .SelectMany(group => group.Select((item, index) =>
        {
            var full = $"{item.Value.Device.Name} · {group.Key}";
            var sameDeviceName = group.Take(index).Count(other => other.Value.Device.Name == item.Value.Device.Name);
            return item.Value.Reading with
            {
                Name = group.Count() == 1 ? group.Key : sameDeviceName == 0 ? full : $"{full} ({sameDeviceName + 1})",
                FullName = full,
                Id = item.Key,
                OnBoard = IsMotherboard(item.Value.Device)
            };
        }))
        .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private static bool IsFanControlName(string name) => Has(name, "Fan") || Has(name, "Pump") || Has(name, "Cool");

    /// <summary>One number for each card. Its total already contains its chip, so they are never added.</summary>
    private static double? CardPower(HardwareDevice device)
    {
        var powers = device.Channels.Where(channel => channel.Type == "Power" && channel.Value is double value && double.IsFinite(value)).ToArray();
        foreach (var part in new[] { "Total", "Board", "Package" })
        {
            var found = powers.FirstOrDefault(channel => Has(channel.Name, part));
            if (found.Value is not null) return found.Value;
        }
        return powers.FirstOrDefault(channel => channel.Name.Equals("GPU", StringComparison.OrdinalIgnoreCase)).Value;
    }

    /// <summary>
    /// The clock of the core a load belongs to. AMD and older Intel processors use the same number in
    /// both names. Hybrid Intel processors name their clocks P-Core and E-Core, in the order in which
    /// the loads count the cores.
    /// </summary>
    private static double? CoreClock(IReadOnlyList<SensorChannel> channels, string loadName)
    {
        if (CoreNumber(loadName) is not int number) return null;
        var clocks = channels.Where(channel => channel.Type == "Clock" && IsCoreClock(channel.Name)).ToArray();
        if (!clocks.Any(channel => Has(channel.Name, "P-Core") || Has(channel.Name, "E-Core")))
            return clocks.FirstOrDefault(channel => CoreNumber(channel.Name) == number).Value;
        var cores = channels.Where(channel => channel.Type == "Load").Select(channel => CoreNumber(channel.Name)).OfType<int>().Distinct().Count();
        return clocks.Length == cores && number >= 1 && number <= cores ? clocks[number - 1].Value : null;
    }

    private static int? CoreNumber(string name)
    {
        var start = name.IndexOf("Core #", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        var digits = new string(name[(start + 6)..].TakeWhile(char.IsAsciiDigit).ToArray());
        return int.TryParse(digits, out var number) ? number : null;
    }

    private static string UnitFor(string type) => type switch
    {
        "Temperature" => "°C",
        "Fan" => "rpm",
        "Clock" => "MHz",
        "Load" or "Control" or "Level" => "%",
        "Power" => "W",
        "Voltage" => "V",
        "Current" => "A",
        "Throughput" => "B/s",
        "Data" => "GB",
        "SmallData" => "MB",
        _ => string.Empty
    };

    private static double? Average(IReadOnlyCollection<double> values) => values.Count == 0 ? null : values.Average();
    private static double? Max(IReadOnlyCollection<double> values) => values.Count == 0 ? null : values.Max();
    private static double? SumOrNull(IReadOnlyCollection<double> values) => values.Count == 0 ? null : values.Sum();
}
