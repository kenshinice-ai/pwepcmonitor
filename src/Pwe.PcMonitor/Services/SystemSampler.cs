using System.Diagnostics;
using LibreHardwareMonitor.Hardware;
using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

public sealed class SystemSampler : IDisposable
{
    private readonly WindowsMetricsReader _windows = new();
    private readonly FanHeaders _fanHeaders = new();
    private readonly SelfMeter _meter = new();
    private readonly bool _enableEnhancedSensors;
    private Computer? _computer;
    private Task? _opening;
    private bool _hardwareAttempted;
    private bool _hardwareInventoryLogged;
    private bool _gpuProviderLogged;
    private bool _pawnIoInstalled;
    private bool _isElevated;
    private int _recheckRequested;
    private int _recheckHandled;
    private string _hardwareStatus = "Basic Windows metrics";

    public SystemSampler(bool enableEnhancedSensors = true)
    {
        _enableEnhancedSensors = enableEnhancedSensors;
        if (!enableEnhancedSensors) _hardwareStatus = "Basic metrics only · safe mode";
    }

    /// <summary>What sampling has cost lately, for Copy diagnostics.</summary>
    public string OwnCost => _meter.Summary;

    public SystemSnapshot Sample()
    {
        var started = Stopwatch.GetTimestamp();
        var snapshot = ReadAll();
        _meter.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return snapshot;
    }

    private SystemSnapshot ReadAll()
    {
        try
        {
            var basic = _windows.Read();
            var hardware = _enableEnhancedSensors ? ReadHardware() : new HardwareMetrics();
            var fans = _fanHeaders.InUse(hardware.Fans);

            return new SystemSnapshot
            {
                Timestamp = DateTimeOffset.Now,
                MachineName = Environment.MachineName,
                ProcessorName = hardware.ProcessorName ?? basic.ProcessorName,
                GpuName = hardware.GpuName ?? "GPU",
                SensorStatus = _hardwareStatus,
                HardwareGeneration = hardware.IsReady ? _recheckHandled : -1,
                TemperatureStatus = hardware.TemperatureStatus,
                Uptime = basic.Uptime,
                CpuUsage = hardware.CpuUsage ?? basic.CpuUsage,
                CpuClockMhz = hardware.CpuClockMhz,
                CpuTemperature = hardware.CpuTemperature,
                CpuTemperatureMax = hardware.CpuTemperatureMax,
                CpuPowerWatts = hardware.CpuPowerWatts,
                GpuUsage = hardware.GpuUsage,
                GpuClockMhz = hardware.GpuClockMhz,
                GpuTemperature = hardware.GpuTemperature,
                GpuTemperatureSource = hardware.GpuTemperatureSource,
                GpuPowerWatts = hardware.GpuPowerWatts,
                MemoryTotal = basic.MemoryTotal,
                MemoryAvailable = basic.MemoryAvailable,
                DiskName = basic.DiskName,
                DiskTotal = basic.DiskTotal,
                DiskFree = basic.DiskFree,
                // LHM physical disks are not reliably mapped to the system volume.
                // Keep their readings in diagnostics rather than mix device identities.
                MotherboardTemperature = hardware.MotherboardTemperature,
                NetworkName = basic.NetworkName,
                IpAddress = basic.IpAddress,
                NetworkDownBytesPerSecond = basic.NetworkDown,
                NetworkUpBytesPerSecond = basic.NetworkUp,
                HasBattery = basic.Battery.Percent is not null,
                BatteryUnknown = basic.Battery is { Present: true, Percent: null },
                BatteryPercent = basic.Battery.Percent ?? 0,
                BatteryCharging = basic.Battery.Charging,
                BatteryOnAc = basic.Battery.OnAc,
                Processes = basic.Processes,
                Cores = hardware.Cores,
                Fans = fans,
                IdleFanHeaders = hardware.Fans.Count - fans.Count,
                Sensors = hardware.Sensors
            };
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("System sample failed", exception);
            return new SystemSnapshot { SensorStatus = "Basic metrics temporarily unavailable" };
        }
    }

    private HardwareMetrics ReadHardware()
    {
        var requested = Volatile.Read(ref _recheckRequested);
        if (!IsStarting && requested != _recheckHandled)
        {
            ResetHardwareAccess();
            _recheckHandled = requested;
        }

        // Opening the hardware layer can take several seconds (6 s measured on a Ryzen 9 5900HX with
        // PawnIO, 2026-12-25). The Windows readings keep coming meanwhile. _computer belongs to the
        // opening task until that task has completed.
        if (!_hardwareAttempted)
        {
            _hardwareAttempted = true;
            _hardwareStatus = "Enhanced sensors starting";
            _opening = Task.Run(OpenHardware);
        }
        if (IsStarting) return new HardwareMetrics();
        if (_computer is null) return new HardwareMetrics { IsReady = true };

        try
        {
            _computer.Accept(new UpdateVisitor());
            var allHardware = Flatten(_computer.Hardware).ToArray();
            if (!_hardwareInventoryLogged)
            {
                var inventory = string.Join(" | ", allHardware.Select(item => $"{item.HardwareType}:{item.Name}[{item.Sensors.Count()}]").Take(64));
                AppDiagnostics.Write($"Hardware inventory: {inventory}");
                var temperatureInventory = string.Join(" | ", allHardware
                    .SelectMany(item => item.Sensors
                        .Where(sensor => sensor.SensorType.ToString() == "Temperature")
                        .Select(sensor => $"{item.Name}/{sensor.Name}"))
                    .Take(48));
                AppDiagnostics.Write($"Temperature inventory: {(string.IsNullOrWhiteSpace(temperatureInventory) ? "none" : temperatureInventory)}");
                _hardwareInventoryLogged = true;
            }
            var metrics = SensorSummary.Summarize(allHardware.Select(Detach).ToArray());
            if (metrics.GpuVendorRecognized && !_gpuProviderLogged)
            {
                AppDiagnostics.Write($"GPU temperature provider: {metrics.GpuProvider}");
                _gpuProviderLogged = true;
            }

            var hasCpuTemperature = metrics.CpuTemperatureMax is not null;
            var hasGpuTemperature = metrics.GpuTemperature is not null;
            _hardwareStatus = BuildHardwareStatus(
                metrics.Sensors.Count,
                metrics.MotherboardTemperature is not null,
                metrics.Fans.Any(item => item.Rpm is > 0),
                hasCpuTemperature,
                hasGpuTemperature);
            return metrics with
            {
                IsReady = true,
                TemperatureStatus = BuildTemperatureStatus(hasCpuTemperature, hasGpuTemperature, metrics.GpuProvider)
            };
        }
        catch (Exception exception)
        {
            var prerequisite = !_pawnIoInstalled
                ? " · PawnIO may be required"
                : !_isElevated
                    ? " · try administrator access"
                    : string.Empty;
            _hardwareStatus = $"Enhanced sensors unavailable · {exception.GetType().Name}{prerequisite}";
            return new HardwareMetrics { IsReady = true };
        }
    }

    public bool IsStarting => _opening is { IsCompleted: false };

    private void OpenHardware()
    {
        if (!OperatingSystem.IsWindows())
        {
            _hardwareStatus = "Hardware sensors require Windows";
            return;
        }

        try
        {
            _pawnIoInstalled = SensorAccessService.IsPawnIoInstalled;
            _isElevated = SensorAccessService.IsElevated;
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                // Motherboard controllers access EC/SMBus registers. Keep that
                // path opt-in so a machine without PawnIO still gets CPU/GPU,
                // storage and Windows-native readings without probing a
                // protected controller.
                IsMotherboardEnabled = _pawnIoInstalled,
                IsControllerEnabled = _pawnIoInstalled,
                IsNetworkEnabled = true,
                IsStorageEnabled = true,
                IsPowerMonitorEnabled = true
            };
            _computer.Open();
            AppDiagnostics.Write($"Hardware access: PawnIO={_pawnIoInstalled}; elevated={_isElevated}; motherboard={_pawnIoInstalled}; controller={_pawnIoInstalled}");
            _hardwareStatus = _pawnIoInstalled ? "Enhanced sensors starting" : "Enhanced sensors starting · PawnIO not installed";
        }
        catch (Exception exception)
        {
            _computer?.Close();
            _computer = null;
            var prerequisite = !_pawnIoInstalled
                ? " · PawnIO may be required"
                : !_isElevated
                    ? " · try administrator access"
                    : string.Empty;
            _hardwareStatus = $"Basic metrics only · {exception.GetType().Name}{prerequisite}";
        }
    }

    /// <summary>
    /// Reopens the hardware layer. The first snapshot with this number or a later one in
    /// HardwareGeneration holds the result. Null in safe mode, where there is nothing to reopen.
    /// </summary>
    public int? RequestHardwareRecheck()
    {
        if (!_enableEnhancedSensors) return null;
        AppDiagnostics.Write("Sensor access recheck requested");
        return Interlocked.Increment(ref _recheckRequested);
    }

    private void ResetHardwareAccess()
    {
        try
        {
            _computer?.Close();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Hardware access reset failed", exception);
        }

        _computer = null;
        _hardwareAttempted = false;
        _hardwareInventoryLogged = false;
        _gpuProviderLogged = false;
        _pawnIoInstalled = false;
        _isElevated = false;
        _hardwareStatus = "Rechecking sensor access";
    }

    private string BuildHardwareStatus(
        int sensorCount,
        bool hasMotherboardTemperature,
        bool hasFanRpm,
        bool hasCpuTemperature,
        bool hasGpuTemperature)
    {
        var status = $"Enhanced sensors · {sensorCount} readings";
        if (!hasMotherboardTemperature || !hasFanRpm || !hasCpuTemperature || !hasGpuTemperature)
        {
            status += " · " + MissingChannelHint(hasCpuTemperature, hasGpuTemperature, hasMotherboardTemperature, hasFanRpm);
        }
        return status;
    }

    private string BuildTemperatureStatus(bool hasCpuTemperature, bool hasGpuTemperature, string gpuTemperatureSource)
    {
        var source = gpuTemperatureSource is not ("GPU provider not detected" or "LibreHardwareMonitor GPU sensor")
            ? $" · {gpuTemperatureSource}"
            : string.Empty;
        if (hasCpuTemperature && hasGpuTemperature) return $"CPU and GPU temperature channels available{source}";

        var missing = !hasCpuTemperature && !hasGpuTemperature
            ? "CPU/GPU temperatures"
            : !hasCpuTemperature ? "CPU temperature" : "GPU temperature";
        return $"{missing} unavailable · {MissingChannelHint(hasCpuTemperature, hasGpuTemperature, false, false, gpuTemperatureSource)}{source}";
    }

    private string MissingChannelHint(
        bool hasCpuTemperature,
        bool hasGpuTemperature,
        bool hasMotherboardTemperature,
        bool hasFanRpm,
        string? gpuTemperatureSource = null)
    {
        if (!hasGpuTemperature && IsVendorGpuSource(gpuTemperatureSource))
        {
            return !hasCpuTemperature && !_pawnIoInstalled
                ? "GPU driver did not expose it; other protected channels may need PawnIO"
                : "not exposed by this GPU driver or hardware";
        }
        if (!_pawnIoInstalled) return "PawnIO may be required; administrator mode alone is not enough";
        if (!_isElevated) return "try administrator access";
        if (!hasCpuTemperature || !hasGpuTemperature) return "not exposed by this hardware or driver";
        if (!hasMotherboardTemperature || !hasFanRpm) return "some board channels may be unsupported";
        return "some channels may be unsupported";
    }

    private static bool IsVendorGpuSource(string? source) =>
        source?.Contains("NVAPI", StringComparison.OrdinalIgnoreCase) == true ||
        source?.Contains("ADL", StringComparison.OrdinalIgnoreCase) == true ||
        source?.Contains("IGCL", StringComparison.OrdinalIgnoreCase) == true;

    private static HardwareDevice Detach(IHardware hardware) => new(
        hardware.HardwareType.ToString(),
        hardware.Name,
        hardware.Identifier.ToString(),
        hardware.Sensors.Select(Detach).ToArray());

    private static SensorChannel Detach(ISensor sensor)
    {
        // The library keeps every reading of the last 24 hours for each sensor. Nothing here uses them.
        if (sensor.ValuesTimeWindow != TimeSpan.Zero) sensor.ValuesTimeWindow = TimeSpan.Zero;
        return new(sensor.SensorType.ToString(), sensor.Name, sensor.Value);
    }

    private static IEnumerable<IHardware> Flatten(IEnumerable<IHardware> roots)
    {
        foreach (var hardware in roots)
        {
            yield return hardware;
            foreach (var child in Flatten(hardware.SubHardware)) yield return child;
        }
    }

    public void Dispose()
    {
        // OpenHardware handles its own exceptions; closing under it would leave the driver open.
        _opening?.Wait();
        _computer?.Close();
        _computer = null;
    }

    private sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer computer) => computer.Traverse(this);
        public void VisitHardware(IHardware hardware)
        {
            hardware.Update();
            foreach (var child in hardware.SubHardware) child.Accept(this);
        }
        public void VisitSensor(ISensor sensor) { }
        public void VisitParameter(IParameter parameter) { }
    }
}
