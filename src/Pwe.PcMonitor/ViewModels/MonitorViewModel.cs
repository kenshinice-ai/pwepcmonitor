using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;

namespace Pwe.PcMonitor.ViewModels;

public sealed class MonitorViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private const int HistoryLength = 89;
    private readonly SystemSampler _sampler;
    private readonly AppSettingsService _settingsService;
    private readonly Queue<double> _cpuHistory = new();
    private readonly Queue<double> _gpuHistory = new();
    private readonly Queue<double> _powerHistory = new();
    private DispatcherTimer? _ageTimer;
    private CancellationTokenSource? _cancellation;
    private Task? _samplingTask;
    private Task? _memoryTask;
    private bool _stopping;
    private SystemSnapshot _snapshot = new();
    private AppSettings _settings;
    private bool _isSampling;
    private bool _memoryActionInProgress;
    private int? _pendingRecheck;

    /// <summary>What the last "Recheck sensors" found. Without it a recheck that changes nothing looks broken.</summary>
    public string RecheckStatus { get; private set; } = string.Empty;
    public bool HasRecheckStatus => RecheckStatus.Length > 0;
    public string MemoryActionStatus { get; private set; } = string.Empty;

    public MonitorViewModel(AppSettingsService settingsService, bool enableEnhancedSensors = true)
    {
        _settingsService = settingsService;
        _settings = settingsService.Load();
        ThemeManager.Apply(_settings.Theme);
        ThemeManager.AppearanceChanged += AppearanceChanged;
        _sampler = new SystemSampler(enableEnhancedSensors);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void AppearanceChanged(object? sender, EventArgs e) => OnPropertyChanged(string.Empty);
    public event EventHandler<SystemSnapshot>? SnapshotUpdated;

    public SystemSnapshot Snapshot
    {
        get => _snapshot;
        private set
        {
            _snapshot = value;
            OnPropertyChanged();
            RaiseAllDisplayProperties();
        }
    }

    public AppSettings Settings => _settings;
    public ObservableCollection<CoreReading> Cores { get; } = [];
    public ObservableCollection<FanReading> Fans { get; } = [];
    public ObservableCollection<ProcessReading> Processes { get; } = [];
    public ObservableCollection<SensorReading> Sensors { get; } = [];

    public IReadOnlyList<double> CpuHistory => _cpuHistory.ToArray();
    public IReadOnlyList<double> GpuHistory => _gpuHistory.ToArray();
    public IReadOnlyList<double> PowerHistory => _powerHistory.ToArray();

    /// <summary>Set while a driver keeps the sampler waiting. Empty when the readings are fresh.</summary>
    public string StaleNotice { get; private set; } = string.Empty;
    public string MachineSummary => StaleNotice.Length > 0 ? StaleNotice : string.Join(" · ",
        new[]
        {
            Snapshot.MachineName,
            Snapshot.MemoryTotal > 0 ? FormatBytes(Snapshot.MemoryTotal, oneDecimal: false) : null,
            Snapshot.Timestamp is not null ? $"up {FormatUptime(Snapshot.Uptime)}" : null
        }.Where(item => !string.IsNullOrWhiteSpace(item)));
    public string SensorStatus => Snapshot.SensorStatus;
    public string CpuValue => Snapshot.CpuUsage is double value ? $"{value:0}%" : string.Empty;
    public string CpuSub => JoinAvailable(FormatGhz(Snapshot.CpuClockMhz), FormatTemperature(Snapshot.CpuTemperatureMax ?? Snapshot.CpuTemperature));
    public string GpuValue => Snapshot.GpuUsage is double value ? $"{value:0}%" : "—";
    public string GpuSub => JoinAvailable(FormatMhz(Snapshot.GpuClockMhz), FormatTemperature(Snapshot.GpuTemperature));
    public double? CombinedPower => SumNullable(Snapshot.CpuPowerWatts, Snapshot.GpuPowerWatts);
    public string PowerValue => CombinedPower is double value ? FormatWatts(value) : "—";
    public string PowerSub => JoinAvailable(
        Snapshot.CpuPowerWatts is double cpu ? $"CPU {FormatWatts(cpu)}" : null,
        Snapshot.GpuPowerWatts is double gpu ? $"GPU {FormatWatts(gpu)}" : null);
    /// <summary>The card already shows the total with its unit; this line only has room for the split.</summary>
    public string PowerSplit => JoinAvailable(
        Snapshot.CpuPowerWatts is double cpu ? $"CPU {cpu:0}" : null,
        Snapshot.GpuPowerWatts is double gpu ? $"GPU {gpu:0}" : null);
    public bool HasHeadlineData => HasCpuData || HasGpuOrPowerData;
    public bool HasCores => Cores.Count > 0;
    public int CoreColumns => Cores.Count > 16 ? (Cores.Count + 1) / 2 : Math.Max(8, Cores.Count);
    public string SampleNotice => Snapshot.SensorStatus == new SystemSnapshot().SensorStatus ? "Reading sensors…" : Snapshot.SensorStatus;
    private bool CpuTemperatureMissing => HasCurrentSample && !HasCpuAverageTemperature && !HasCpuMaxTemperature;
    public bool NeedsElevation => CpuTemperatureMissing && Snapshot.TemperatureStatus.Contains("administrator access", StringComparison.OrdinalIgnoreCase);
    public bool NeedsPawnIo => CpuTemperatureMissing && Snapshot.TemperatureStatus.Contains("PawnIO", StringComparison.OrdinalIgnoreCase);
    public string CpuTemperatureHint => NeedsElevation ? "CPU temperature: one step left. Restart with access. Windows asks each time, so do this again after you sign in."
        : NeedsPawnIo ? "CPU temperature takes two steps. First install PawnIO, a free Windows driver from another maker. Then restart with access, once after each sign-in."
        : string.Empty;
    public bool HasCpuTemperatureHint => NeedsElevation || NeedsPawnIo;
    public bool HasThermalCard => HasThermalReadings || HasCpuTemperatureHint || HasRecheckStatus;
    public string CompactSecondaryLabel => HasGpuData ? "GPU" : HasBattery ? "BAT" : HasPowerData ? "POWER" : string.Empty;
    public string CompactSecondaryDescription => $"{CompactSecondaryLabel} · {CompactSecondaryValue} · {GpuSubIfSelected}";
    private string GpuSubIfSelected => HasGpuData ? GpuSub : CompactSecondarySub;
    public string CompactSecondaryValue => HasGpuData
        ? HasGpuUsage ? GpuValue
            : Snapshot.GpuTemperature is > 0 ? FormatTemperature(Snapshot.GpuTemperature)
            : Snapshot.GpuClockMhz is > 0 ? $"{Snapshot.GpuClockMhz / 1000:0.0}G"
            : string.Empty
        : HasBattery ? BatteryValue
        : HasPowerData ? PowerValue
        : string.Empty;
    public string CompactSecondarySub => HasGpuData
        ? HasGpuUsage && HasGpuSub ? GpuSub : string.Empty
        : HasBattery ? BatteryState
        : HasPowerData && HasPowerSub ? PowerSub
        : string.Empty;
    public HealthState CompactSecondaryHealth => HasGpuData ? GpuHealth : HasBattery ? HealthState.Calm : HasPowerData ? PowerHealth : HealthState.Calm;
    public bool HasCompactSecondary => HasGpuData || HasBattery || HasPowerData;
    public bool HasCompactSecondarySub => !string.IsNullOrWhiteSpace(CompactSecondarySub) && CompactSecondarySub != "—";
    public bool HasCompactGpu => HasGpuData;
    public bool HasCompactBattery => !HasGpuData && HasBattery;
    public bool HasCompactPower => !HasGpuData && !HasBattery && HasPowerData;
    public string CpuAverageTemperature => FormatTemperatureDetailed(Snapshot.CpuTemperature);
    public string CpuMaxTemperature => FormatTemperatureDetailed(Snapshot.CpuTemperatureMax);
    public string GpuTemperature => FormatTemperatureDetailed(Snapshot.GpuTemperature);
    public string GpuTemperatureSource => Snapshot.GpuTemperatureSource;
    public bool HasGpuTemperatureSource => !Snapshot.GpuTemperatureSource.Equals("GPU provider not detected", StringComparison.OrdinalIgnoreCase);
    public string DiskTemperature => FormatTemperatureDetailed(Snapshot.DiskTemperature);
    public string MotherboardTemperature => FormatTemperatureDetailed(Snapshot.MotherboardTemperature);
    public string TemperatureStatus => Snapshot.TemperatureStatus;
    public string MemoryValue => $"{FormatBytes(Snapshot.MemoryUsed)}";
    public string MemoryTotal => $"of {FormatBytes(Snapshot.MemoryTotal)}";
    public string MemoryAvailable => FormatBytes(Snapshot.MemoryAvailable);
    public string MemoryPressure => Snapshot.MemoryHealth switch { HealthState.Hot => "Critical", HealthState.Warm => "Elevated", _ => "Normal" };
    public string DiskValue => $"{Snapshot.DiskUsedPercent:0}%";
    public string DiskFree => $"{FormatBytes((ulong)Math.Max(0, Snapshot.DiskFree), oneDecimal: false)} free";
    public string DiskSummary => $"{DiskFree} of {FormatBytes((ulong)Math.Max(0, Snapshot.DiskTotal), oneDecimal: false)}";
    public string DiskRead => FormatRate(Snapshot.DiskReadBytesPerSecond);
    public string DiskWrite => FormatRate(Snapshot.DiskWriteBytesPerSecond);
    public string NetworkDown => FormatRate(Snapshot.NetworkDownBytesPerSecond);
    public string NetworkUp => FormatRate(Snapshot.NetworkUpBytesPerSecond);
    public string BatteryValue => $"{Snapshot.BatteryPercent}%";
    public string BatteryState => Snapshot.BatteryCharging ? "charging" : Snapshot.BatteryOnAc ? "on power" : "on battery";
    public string FanSummary => Fans.Count == 0 ? "No readable fan sensors" : $"{Fans.Count} readable channel{(Fans.Count == 1 ? "" : "s")}";
    private FanReading? FastestFan => Fans.OrderByDescending(fan => fan.Rpm ?? -1).ThenByDescending(fan => fan.Percent).FirstOrDefault();
    public string FanValue => FastestFan?.DisplayValue ?? "—";
    public string FanSub => Fans.Count switch
    {
        0 => "no readable channel",
        1 => FastestFan!.Name,
        _ => $"fastest of {Fans.Count}"
    };
    public string SensorAccessHint => NeedsSensorAccess
        ? Snapshot.SensorStatus.Contains("PawnIO", StringComparison.OrdinalIgnoreCase)
            ? "PawnIO is optional. Current native sensors stay available; choose Get PawnIO only for board, fan or deeper temperature channels, then Recheck sensors."
            : "Some channels need administrator access before they can be read; choose Recheck sensors after changing access."
        : string.Empty;
    public string OverallLabel => Snapshot.OverallHealth switch
    {
        HealthState.Hot => $"HOT · {Snapshot.OverallCause}",
        HealthState.Warm => $"WARM · {Snapshot.OverallCause}",
        _ => "CALM"
    };
    public HealthState OverallHealth => Snapshot.OverallHealth;
    public bool HasCurrentSample => Snapshot.Timestamp is not null;
    public HealthState CpuHealth => Snapshot.CpuHealth;
    public HealthState GpuHealth => Snapshot.GpuHealth;
    public HealthState PowerHealth => HealthRules.Grade(CombinedPower, 150, 300);
    public HealthState MemoryHealth => Snapshot.MemoryHealth;
    public HealthState DiskHealth => Snapshot.DiskHealth;
    public bool HasBattery => Snapshot.HasBattery;
    public bool HasCpuUsage => Snapshot.CpuUsage is not null;
    public bool HasCpuData => HasCpuUsage || HasCpuSub;
    public bool HasNetworkDown => Snapshot.NetworkDownBytesPerSecond is not null;
    public bool HasNetworkUp => Snapshot.NetworkUpBytesPerSecond is not null;
    public bool HasCpuSub => HasPositive(Snapshot.CpuClockMhz) || HasPositive(Snapshot.CpuTemperatureMax ?? Snapshot.CpuTemperature);
    public bool HasCpuAverageTemperature => HasPositive(Snapshot.CpuTemperature);
    public bool HasCpuMaxTemperature => HasPositive(Snapshot.CpuTemperatureMax);
    public bool HasGpuUsage => Snapshot.GpuUsage is not null;
    public bool HasGpuSub => HasPositive(Snapshot.GpuClockMhz) || HasPositive(Snapshot.GpuTemperature);
    public bool HasGpuTemperature => HasPositive(Snapshot.GpuTemperature);
    public bool HasGpuData => HasGpuUsage || HasGpuSub;
    public bool HasPowerData => CombinedPower is not null;
    public bool HasPowerSub => Snapshot.CpuPowerWatts is not null || Snapshot.GpuPowerWatts is not null;
    public bool HasGpuOrPowerData => HasGpuData || HasPowerData;
    public bool HasGpuAndPowerData => HasGpuData && HasPowerData;
    public bool HasThermalReadings => HasCpuAverageTemperature || HasCpuMaxTemperature || HasGpuTemperature || HasPositive(Snapshot.DiskTemperature) || HasPositive(Snapshot.MotherboardTemperature);
    public bool HasMotherboardTemperature => HasPositive(Snapshot.MotherboardTemperature);
    public bool HasDiskTemperature => HasPositive(Snapshot.DiskTemperature);
    public bool HasMemoryData => Snapshot.MemoryTotal > 0;
    public bool HasDiskData => Snapshot.DiskTotal > 0;
    public bool HasDiskRead => Snapshot.DiskReadBytesPerSecond is not null;
    public bool HasDiskWrite => Snapshot.DiskWriteBytesPerSecond is not null;
    public bool HasNetworkData => !Snapshot.NetworkName.Equals("Network", StringComparison.OrdinalIgnoreCase) || HasNetworkAddress || Snapshot.NetworkDownBytesPerSecond > 0 || Snapshot.NetworkUpBytesPerSecond > 0;
    public bool HasNetworkAddress => !string.IsNullOrWhiteSpace(Snapshot.IpAddress) && !Snapshot.IpAddress.Equals("—", StringComparison.Ordinal);
    public bool HasProcesses => Processes.Count > 0;
    public bool HasFans => Fans.Any(item => item.Rpm is >= 0 || item.Percent is >= 0);
    public bool HasThermalOrMemoryData => HasThermalCard || HasMemoryData;
    public bool HasFansOrDiskData => HasFans || HasDiskData;
    public bool HasBatteryOrNetworkData => HasBattery || HasNetworkData;
    public IReadOnlyList<string> SensorDiagnostics => BuildSensorDiagnostics();
    public bool HasSensorDiagnostics => SensorDiagnostics.Count > 0;
    public bool IsMemoryActionInProgress => _memoryActionInProgress;
    public bool CanOptimizeMemory => HasMemoryData && !_memoryActionInProgress && !_stopping;
    public bool HasMemoryActionStatus => !string.IsNullOrWhiteSpace(MemoryActionStatus);
    public bool NeedsSensorAccess => Snapshot.SensorStatus.Contains("PawnIO", StringComparison.OrdinalIgnoreCase) ||
                                     Snapshot.SensorStatus.Contains("administrator", StringComparison.OrdinalIgnoreCase) ||
                                     Snapshot.TemperatureStatus.Contains("PawnIO", StringComparison.OrdinalIgnoreCase);
    public bool ShowSensors => _settings.ShowAllSensors;
    public bool ShowFloatingWidget => _settings.ShowFloatingWidget;
    public double RefreshSeconds => _settings.RefreshSeconds;
    public ThemePreference Theme => _settings.Theme;

    public void Start()
    {
        if (_cancellation is not null) return;
        _cancellation = new CancellationTokenSource();
        _samplingTask = SamplingLoopAsync(_cancellation.Token);
        // The sampler waits for the driver, so only something outside it can notice that it is stuck.
        _ageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _ageTimer.Tick += (_, _) => CheckAge(DateTimeOffset.Now);
        _ageTimer.Start();
    }

    internal void CheckAge(DateTimeOffset now)
    {
        var notice = Snapshot.Timestamp is { } taken && SampleAge.IsStale(taken, now, RefreshSeconds)
            ? $"Readings are {SampleAge.Text(taken, now)} old · waiting for the sensors"
            : string.Empty;
        if (notice == StaleNotice) return;
        StaleNotice = notice;
        OnPropertyChanged(nameof(StaleNotice));
        OnPropertyChanged(nameof(MachineSummary));
    }

    public void SetRefresh(double seconds)
    {
        if (!AppSettings.IsRefreshChoice(seconds)) return;
        _settings = _settings with { RefreshSeconds = seconds };
        _settingsService.Save(_settings);
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(RefreshSeconds));
    }

    public void SetTheme(ThemePreference theme)
    {
        _settings = _settings with { Theme = theme };
        _settingsService.Save(_settings);
        ThemeManager.Apply(theme);
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(string.Empty);
    }

    public void ToggleSensors()
    {
        _settings = _settings with { ShowAllSensors = !_settings.ShowAllSensors };
        _settingsService.Save(_settings);
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(ShowSensors));
    }

    public void ToggleFloatingWidget()
    {
        _settings = _settings with { ShowFloatingWidget = !_settings.ShowFloatingWidget };
        _settingsService.Save(_settings);
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(ShowFloatingWidget));
    }

    public void MarkTrayHintShown()
    {
        _settings = _settings with { TrayHintShown = true };
        _settingsService.Save(_settings);
    }

    public void SaveWidgetPosition(int right, int top)
    {
        _settings = _settings with { WidgetRight = right, WidgetTop = top };
        _settingsService.Save(_settings);
    }

    public void RecheckSensors()
    {
        _pendingRecheck = _sampler.RequestHardwareRecheck();
        SetRecheckStatus(_pendingRecheck is null ? "Safe mode is on, so the sensors stay closed." : "Checking the sensors…");
    }

    /// <summary>Once the dashboard has been read and closed, the answer has done its job.</summary>
    public void DashboardClosed()
    {
        if (_pendingRecheck is null && HasRecheckStatus) SetRecheckStatus(string.Empty);
    }

    private void SetRecheckStatus(string text)
    {
        RecheckStatus = text;
        OnPropertyChanged(nameof(RecheckStatus));
        OnPropertyChanged(nameof(HasRecheckStatus));
        OnPropertyChanged(nameof(HasThermalCard));
    }

    private void FinishRecheck(SystemSnapshot snapshot)
    {
        if (_pendingRecheck is not int pending || snapshot.HardwareGeneration < pending) return;
        _pendingRecheck = null;
        SetRecheckStatus(!CpuTemperatureMissing ? "Checked: the CPU temperature is there."
            : NeedsPawnIo ? "Checked: PawnIO is not installed yet."
            : NeedsElevation ? "Checked: PawnIO is there. One step left: restart with access."
            : "Checked: this PC does not report a CPU temperature.");
    }

    public Task OptimizeMemoryAsync()
    {
        if (!CanOptimizeMemory) return Task.CompletedTask;
        return _memoryTask = OptimizeMemoryCoreAsync();
    }

    private async Task OptimizeMemoryCoreAsync()
    {
        if (!CanOptimizeMemory || _memoryActionInProgress) return;

        _memoryActionInProgress = true;
        MemoryActionStatus = "Measuring eligible session processes…";
        OnPropertyChanged(nameof(IsMemoryActionInProgress));
        OnPropertyChanged(nameof(CanOptimizeMemory));
        OnPropertyChanged(nameof(MemoryActionStatus));
        OnPropertyChanged(nameof(HasMemoryActionStatus));

        try
        {
            var result = await Task.Run(MemoryOptimizer.TrimCurrentUserSession);
            MemoryActionStatus = result.TrimmedProcesses > 0
                ? $"Trimmed {result.TrimmedProcesses} process{(result.TrimmedProcesses == 1 ? "" : "es")} · estimated {FormatBytes((ulong)Math.Max(0, result.EstimatedBytesReleased))} working-set reduction · {result.SkippedProcesses} skipped"
                : "No eligible session-process working sets could be trimmed";
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Memory optimization failed", exception);
            MemoryActionStatus = "Memory optimization was unavailable";
        }
        finally
        {
            _memoryActionInProgress = false;
            OnPropertyChanged(nameof(IsMemoryActionInProgress));
            OnPropertyChanged(nameof(CanOptimizeMemory));
            OnPropertyChanged(nameof(MemoryActionStatus));
            OnPropertyChanged(nameof(HasMemoryActionStatus));
        }
    }

    private async Task SamplingLoopAsync(CancellationToken cancellationToken)
    {
        var firstSample = true;
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!_isSampling)
            {
                _isSampling = true;
                try
                {
                    var next = await Task.Run(_sampler.Sample, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!_stopping) ApplySnapshot(next);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    // Showing the readings failed, since Sample() handles its own errors. Showing one
                    // more thing here could fail the same way and end the loop for good.
                    AppDiagnostics.Write("Sampling loop failed", exception);
                }
                finally
                {
                    _isSampling = false;
                }
            }

            try
            {
                // CPU load needs two samples, and the sensors open in the background: look again soon.
                await Task.Delay(TimeSpan.FromSeconds(firstSample || _sampler.IsStarting ? 0.5 : _settings.RefreshSeconds), cancellationToken);
                firstSample = false;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void ApplySnapshot(SystemSnapshot next)
    {
        Snapshot = next;
        CheckAge(DateTimeOffset.Now);
        Replace(Cores, next.Cores);
        Replace(Fans, next.Fans.Where(item => item.Rpm is >= 0 || item.Percent is >= 0));
        Replace(Processes, next.Processes);
        Replace(Sensors, _settings.ShowAllSensors ? next.Sensors : next.Sensors.Take(24));
        Push(_cpuHistory, next.CpuUsage);
        Push(_gpuHistory, next.GpuUsage);
        Push(_powerHistory, CombinedPower);
        OnPropertyChanged(nameof(CoreColumns));
        OnPropertyChanged(nameof(HasCores));
        OnPropertyChanged(nameof(CpuHistory));
        OnPropertyChanged(nameof(GpuHistory));
        OnPropertyChanged(nameof(PowerHistory));
        OnPropertyChanged(nameof(HasFans));
        OnPropertyChanged(nameof(HasProcesses));
        OnPropertyChanged(nameof(HasThermalOrMemoryData));
        OnPropertyChanged(nameof(HasFansOrDiskData));
        OnPropertyChanged(nameof(HasBatteryOrNetworkData));
        OnPropertyChanged(nameof(FanSummary));
        OnPropertyChanged(nameof(FanValue));
        OnPropertyChanged(nameof(FanSub));
        OnPropertyChanged(nameof(SensorDiagnostics));
        OnPropertyChanged(nameof(HasSensorDiagnostics));
        FinishRecheck(next);
        SnapshotUpdated?.Invoke(this, next);
    }

    private void RaiseAllDisplayProperties()
    {
        foreach (var name in new[]
        {
            nameof(HasHeadlineData), nameof(SampleNotice), nameof(PowerSplit), nameof(NeedsElevation), nameof(NeedsPawnIo), nameof(CpuTemperatureHint), nameof(HasCpuTemperatureHint), nameof(HasThermalCard),
            nameof(HasCurrentSample), nameof(HasCpuData), nameof(HasCpuUsage), nameof(HasNetworkDown), nameof(HasNetworkUp), nameof(CompactSecondaryDescription),
            nameof(MachineSummary), nameof(SensorStatus), nameof(CpuValue), nameof(CpuSub), nameof(GpuValue), nameof(GpuSub),
            nameof(CombinedPower), nameof(PowerValue), nameof(PowerSub), nameof(CompactSecondaryLabel), nameof(CompactSecondaryValue), nameof(CompactSecondarySub), nameof(CompactSecondaryHealth), nameof(HasCompactSecondary), nameof(HasCompactSecondarySub), nameof(HasCompactGpu), nameof(HasCompactBattery), nameof(HasCompactPower), nameof(CpuAverageTemperature), nameof(CpuMaxTemperature),
            nameof(GpuTemperature), nameof(GpuTemperatureSource), nameof(HasGpuTemperatureSource), nameof(DiskTemperature), nameof(MemoryValue), nameof(MemoryTotal), nameof(MemoryAvailable),
            nameof(MemoryPressure), nameof(DiskValue), nameof(DiskFree), nameof(DiskSummary), nameof(DiskRead), nameof(DiskWrite), nameof(NetworkDown),
            nameof(NetworkUp), nameof(BatteryValue), nameof(BatteryState), nameof(OverallLabel), nameof(OverallHealth), nameof(CpuHealth),
            nameof(GpuHealth), nameof(PowerHealth), nameof(MemoryHealth), nameof(DiskHealth), nameof(HasBattery),
            nameof(MotherboardTemperature), nameof(TemperatureStatus), nameof(SensorAccessHint), nameof(NeedsSensorAccess),
            nameof(FanValue), nameof(FanSub), nameof(HasCpuSub), nameof(HasCpuAverageTemperature), nameof(HasCpuMaxTemperature),
            nameof(HasGpuUsage), nameof(HasGpuSub), nameof(HasGpuTemperature), nameof(HasGpuData), nameof(HasPowerData), nameof(HasPowerSub), nameof(HasGpuOrPowerData), nameof(HasGpuAndPowerData),
            nameof(HasThermalReadings), nameof(HasMotherboardTemperature), nameof(HasDiskTemperature), nameof(HasMemoryData), nameof(HasDiskData),
            nameof(HasDiskRead), nameof(HasDiskWrite), nameof(HasNetworkData), nameof(HasNetworkAddress), nameof(HasProcesses),
            nameof(HasThermalOrMemoryData), nameof(HasFansOrDiskData), nameof(HasBatteryOrNetworkData), nameof(CanOptimizeMemory),
            nameof(MemoryActionStatus), nameof(HasMemoryActionStatus), nameof(SensorDiagnostics), nameof(HasSensorDiagnostics)
        }) OnPropertyChanged(name);
    }

    private IReadOnlyList<string> BuildSensorDiagnostics()
    {
        var diagnostics = new List<string>();
        AddDiagnostic(diagnostics, Snapshot.SensorStatus, "Basic Windows metrics");
        if (!HasCpuUsage) diagnostics.Add("CPU usage: unavailable or initializing");
        if (Snapshot.Timestamp is null) diagnostics.Add("No successful current sample");
        if (HasNetworkData && (!HasNetworkDown || !HasNetworkUp)) diagnostics.Add("Network rate: initializing adapter baseline");

        if (!HasCpuAverageTemperature && !HasCpuMaxTemperature)
            diagnostics.Add("CPU temperature: no readable channel");
        if (!HasGpuTemperature && (HasGpuData || !Snapshot.GpuName.Equals("GPU", StringComparison.OrdinalIgnoreCase)))
            diagnostics.Add($"GPU temperature: no readable channel ({Snapshot.GpuTemperatureSource})");
        if (!HasMotherboardTemperature)
            diagnostics.Add("Motherboard temperature: no readable channel");
        if (!HasFans)
            diagnostics.Add(Snapshot.IdleFanHeaders > 0 ? "Fans: none has turned since the app started" : "Fan RPM: no readable channel");
        else if (Snapshot.IdleFanHeaders > 0)
            diagnostics.Add($"Fans: {Snapshot.IdleFanHeaders} board connector{(Snapshot.IdleFanHeaders == 1 ? " has" : "s have")} not turned since the start; see All Sensors");
        if (HasDiskData)
            diagnostics.Add(Snapshot.Sensors.Any(sensor => sensor.DeviceType == "Storage" && sensor.Type is "Temperature" or "Throughput")
                ? "Drives: temperature and speed are in All Sensors; the app cannot tell which drive holds the system volume"
                : "Drives: no readable temperature or speed channel");
        if (!HasMemoryData)
            diagnostics.Add("Memory: unavailable");
        if (!HasNetworkData)
            diagnostics.Add("Network adapter: unavailable");
        if (!HasBattery)
            diagnostics.Add(Snapshot.BatteryUnknown ? "Battery: Windows cannot tell how full it is" : "Battery: no battery detected");
        AddDiagnostic(diagnostics, Snapshot.TemperatureStatus, "");

        return diagnostics
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public string BuildDiagnosticsReport() => DiagnosticsReport.Build(
        Snapshot, SensorDiagnostics, typeof(MonitorViewModel).Assembly.GetName().Version?.ToString(3) ?? "?",
        System.Runtime.InteropServices.RuntimeInformation.OSDescription,
        SensorAccessService.IsElevated, SensorAccessService.IsPawnIoInstalled, $"{_sampler.OwnCost} · every {RefreshSeconds:0} s", Environment.MachineName, Environment.UserName);

    private static void AddDiagnostic(List<string> diagnostics, string? value, string ignoredValue)
    {
        if (!string.IsNullOrWhiteSpace(value) && !value.Equals(ignoredValue, StringComparison.OrdinalIgnoreCase))
            diagnostics.Add(value);
    }

    private static bool HasPositive(double? value) => value is > 0;

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    private static void Push(Queue<double> queue, double? value)
    {
        queue.Enqueue(value ?? double.NaN);
        while (queue.Count > HistoryLength) queue.Dequeue();
    }

    private static double? SumNullable(double? first, double? second) =>
        first is null && second is null ? null : (first ?? 0) + (second ?? 0);

    private static string JoinAvailable(params string?[] parts)
    {
        var available = parts.Where(part => !string.IsNullOrWhiteSpace(part) && part != "—").ToArray();
        return available.Length == 0 ? "—" : string.Join(" · ", available);
    }

    /// <summary>Sizes count in 1024s and still say GB, as Task Manager and Explorer do.</summary>
    public static string FormatBytes(ulong bytes, bool oneDecimal = true) => Format(bytes, 1024, oneDecimal);

    private static string Format(double value, double step, bool oneDecimal)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (value >= step && unit < units.Length - 1) { value /= step; unit++; }
        return oneDecimal && value < 100 ? $"{value:0.0} {units[unit]}" : $"{value:0} {units[unit]}";
    }

    /// <summary>Transfer rates count in thousands, as network and drive speeds do.</summary>
    public static string FormatRate(double? bytesPerSecond) => bytesPerSecond is null ? "—" : $"{Format(Math.Max(0, bytesPerSecond.Value), 1000, oneDecimal: true)}/s";
    private static string FormatTemperature(double? value) => value is > 0 ? $"{value:0}°" : "—";
    private static string FormatTemperatureDetailed(double? value) => value is > 0 ? $"{value:0.0}°C" : "—";
    private static string FormatMhz(double? value) => value is > 0 ? $"{value:0} MHz" : "—";
    private static string FormatGhz(double? value) => value is > 0 ? $"{value / 1000:0.00} GHz" : "—";
    private static string FormatWatts(double value) => value >= 10 ? $"{value:0} W" : $"{value:0.0} W";
    private static string FormatUptime(TimeSpan uptime) => uptime.TotalDays >= 1
        ? $"{(int)uptime.TotalDays}d {uptime.Hours}h"
        : uptime.TotalHours >= 1 ? $"{(int)uptime.TotalHours}h {uptime.Minutes}m" : $"{uptime.Minutes}m";

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public async ValueTask DisposeAsync()
    {
        if (_stopping) return;
        _stopping = true;
        _ageTimer?.Stop();
        ThemeManager.AppearanceChanged -= AppearanceChanged;
        _cancellation?.Cancel();
        if (_samplingTask is not null) await _samplingTask;
        if (_memoryTask is not null) await _memoryTask;
        _cancellation?.Dispose();
        _cancellation = null;
        await Task.Run(_sampler.Dispose).ConfigureAwait(false);
    }
}
