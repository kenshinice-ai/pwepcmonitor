using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;
using static Pwe.PcMonitor.Services.Localizer;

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
        Current.Apply(_settings.Language);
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
    // For screen readers, which cannot see a line or a row of bars.
    public string CpuHistoryDescription => DescribeHistory(T("CPU load"), _cpuHistory, "%");
    public string GpuHistoryDescription => DescribeHistory(T("GPU load"), _gpuHistory, "%");
    public string PowerHistoryDescription => DescribeHistory(T("Power"), _powerHistory, " W");
    public string CoresDescription => Cores.Count == 0 ? string.Empty
        : T("{0} threads, the busiest at {1:0}%", Cores.Count, Cores.Max(core => core.LoadPercent));

    private static string DescribeHistory(string name, IEnumerable<double> values, string unit)
    {
        var known = values.Where(double.IsFinite).ToArray();
        return known.Length == 0 ? T("{0}, no readings yet", name)
            : T("{0}, now {1:0}{4}, between {2:0} and {3:0}{4} lately", name, known[^1], known.Min(), known.Max(), unit);
    }

    public string MachineSummary => StaleNotice.Length > 0 ? StaleNotice : string.Join(" · ",
        new[]
        {
            Snapshot.MachineName,
            Snapshot.MemoryTotal > 0 ? FormatBytes(Snapshot.MemoryTotal, oneDecimal: false) : null,
            Snapshot.Timestamp is not null ? T("up {0}", FormatUptime(Snapshot.Uptime)) : null
        }.Where(item => !string.IsNullOrWhiteSpace(item)));
    public string SensorStatus => Status(Snapshot.SensorStatus);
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
    public string SampleNotice => Snapshot.SensorStatus == new SystemSnapshot().SensorStatus ? T("Reading sensors…") : SensorStatus;
    private bool CpuTemperatureMissing => HasCurrentSample && !HasCpuAverageTemperature && !HasCpuMaxTemperature;
    public bool NeedsElevation => CpuTemperatureMissing && Snapshot.TemperatureStatus.Contains("administrator access", StringComparison.OrdinalIgnoreCase);
    public bool NeedsPawnIo => CpuTemperatureMissing && Snapshot.TemperatureStatus.Contains("PawnIO", StringComparison.OrdinalIgnoreCase);
    public string CpuTemperatureHint => NeedsElevation ? T("CPU temperature: one step left. Restart with access. Windows asks each time, so do this again after you sign in.")
        : NeedsPawnIo ? T("CPU temperature takes two steps. First install PawnIO, a free Windows driver from another maker. Then restart with access, once after each sign-in.")
        : string.Empty;
    public bool HasCpuTemperatureHint => NeedsElevation || NeedsPawnIo;
    public bool HasThermalCard => HasThermalReadings || HasCpuTemperatureHint || HasRecheckStatus;
    public string CompactSecondaryLabel => HasGpuData ? "GPU" : HasBattery ? "BAT" : HasPowerData ? "POWER" : string.Empty;
    public string CompactSecondaryDescription => $"{(CompactSecondaryLabel.Length > 0 ? T(CompactSecondaryLabel) : string.Empty)} · {CompactSecondaryValue} · {GpuSubIfSelected}";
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
    public bool HasCompactGpu => HasGpuData;
    public bool HasCompactBattery => !HasGpuData && HasBattery;
    public bool HasCompactPower => !HasGpuData && !HasBattery && HasPowerData;
    public string CpuAverageTemperature => FormatTemperatureDetailed(Snapshot.CpuTemperature);
    public string CpuMaxTemperature => FormatTemperatureDetailed(Snapshot.CpuTemperatureMax);
    public string GpuTemperature => FormatTemperatureDetailed(Snapshot.GpuTemperature);
    public string MotherboardTemperature => FormatTemperatureDetailed(Snapshot.MotherboardTemperature);
    public string TemperatureStatus => Snapshot.TemperatureStatus;
    public string MemoryValue => $"{FormatBytes(Snapshot.MemoryUsed)}";
    public string MemoryTotal => T("of {0}", FormatBytes(Snapshot.MemoryTotal));
    public string MemoryAvailable => FormatBytes(Snapshot.MemoryAvailable);
    public string MemoryFree => T("{0} free", MemoryAvailable);
    public string MemoryPressure => Snapshot.MemoryHealth switch { HealthState.Hot => T("Critical"), HealthState.Warm => T("Elevated"), _ => T("Normal") };
    public string DiskValue => $"{Snapshot.DiskUsedPercent:0}%";
    public string DiskFree => T("{0} free", FormatBytes((ulong)Math.Max(0, Snapshot.DiskFree), oneDecimal: false));
    public string DiskSummary => T("{0} of {1}", DiskFree, FormatBytes((ulong)Math.Max(0, Snapshot.DiskTotal), oneDecimal: false));
    public string NetworkDown => FormatRate(Snapshot.NetworkDownBytesPerSecond);
    public string NetworkUp => FormatRate(Snapshot.NetworkUpBytesPerSecond);
    public string BatteryValue => $"{Snapshot.BatteryPercent}%";
    public string BatteryState => Snapshot.BatteryCharging ? T("charging") : Snapshot.BatteryOnAc ? T("on power") : T("on battery");
    private FanReading? FastestFan => Fans.OrderByDescending(fan => fan.Rpm ?? -1).ThenByDescending(fan => fan.Percent).FirstOrDefault();
    public string FanValue => FastestFan?.DisplayValue ?? "—";
    public string FanSub => Fans.Count switch
    {
        0 => T("no readable channel"),
        1 => FastestFan!.Name,
        _ => T("fastest of {0}", Fans.Count)
    };
    public string OverallLabel => Snapshot.OverallHealth switch
    {
        HealthState.Hot => T("HOT · {0}", Snapshot.OverallCause),
        HealthState.Warm => T("WARM · {0}", Snapshot.OverallCause),
        _ => T("CALM")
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
    public bool HasThermalReadings => HasCpuAverageTemperature || HasCpuMaxTemperature || HasGpuTemperature || HasPositive(Snapshot.MotherboardTemperature);
    public bool HasMotherboardTemperature => HasPositive(Snapshot.MotherboardTemperature);
    public bool HasMemoryData => Snapshot.MemoryTotal > 0;
    public bool HasDiskData => Snapshot.DiskTotal > 0;
    public bool HasNetworkData => !Snapshot.NetworkName.Equals("Network", StringComparison.OrdinalIgnoreCase) || HasNetworkAddress || Snapshot.NetworkDownBytesPerSecond > 0 || Snapshot.NetworkUpBytesPerSecond > 0;
    public bool HasNetworkAddress => !string.IsNullOrWhiteSpace(Snapshot.IpAddress) && !Snapshot.IpAddress.Equals("—", StringComparison.Ordinal);
    public bool HasProcesses => Processes.Count > 0;
    public bool HasFans => Fans.Any(item => item.Rpm is >= 0 || item.Percent is >= 0);
    public bool HasThermalOrMemoryData => HasThermalCard || HasMemoryData;
    public bool HasFansOrDiskData => HasFans || HasDiskData;
    public bool HasBatteryOrNetworkData => HasBattery || HasNetworkData;
    public IReadOnlyList<string> SensorDiagnostics => BuildSensorDiagnostics();
    public bool IsMemoryActionInProgress => _memoryActionInProgress;
    public bool CanOptimizeMemory => HasMemoryData && !_memoryActionInProgress && !_stopping;
    public bool HasMemoryActionStatus => !string.IsNullOrWhiteSpace(MemoryActionStatus);
    public bool ShowSensors => _settings.ShowAllSensors;
    public bool ShowFloatingWidget => _settings.ShowFloatingWidget;
    public double RefreshSeconds => _settings.RefreshSeconds;
    public ThemePreference Theme => _settings.Theme;
    public LanguagePreference Language => _settings.Language;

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
            ? T("Readings are {0} old · waiting for the sensors", SampleAge.Text(taken, now))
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

    public void SetLanguage(LanguagePreference language)
    {
        _settings = _settings with { Language = language };
        _settingsService.Save(_settings);
        Current.Apply(language);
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
        SetRecheckStatus(_pendingRecheck is null ? T("Safe mode is on, so the sensors stay closed.") : T("Checking the sensors…"));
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
        SetRecheckStatus(!CpuTemperatureMissing ? T("Checked: the CPU temperature is there.")
            : NeedsPawnIo ? T("Checked: PawnIO is not installed yet.")
            : NeedsElevation ? T("Checked: PawnIO is there. One step left: restart with access.")
            : T("Checked: this PC does not report a CPU temperature."));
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
        MemoryActionStatus = T("Measuring eligible session processes…");
        OnPropertyChanged(nameof(IsMemoryActionInProgress));
        OnPropertyChanged(nameof(CanOptimizeMemory));
        OnPropertyChanged(nameof(MemoryActionStatus));
        OnPropertyChanged(nameof(HasMemoryActionStatus));

        try
        {
            var result = await Task.Run(MemoryOptimizer.TrimCurrentUserSession);
            MemoryActionStatus = result.TrimmedProcesses > 0
                ? DescribeTrim(result)
                : T("No eligible session-process working sets could be trimmed");
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Memory optimization failed", exception);
            MemoryActionStatus = T("Memory optimization was unavailable");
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

    private static string DescribeTrim(MemoryTrimResult result)
    {
        var released = FormatBytes((ulong)Math.Max(0, result.EstimatedBytesReleased));
        return result.TrimmedProcesses == 1
            ? T("Trimmed {0} process · estimated {1} working-set reduction · {2} skipped", 1, released, result.SkippedProcesses)
            : T("Trimmed {0} processes · estimated {1} working-set reduction · {2} skipped", result.TrimmedProcesses, released, result.SkippedProcesses);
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
        OnPropertyChanged(nameof(CpuHistoryDescription));
        OnPropertyChanged(nameof(GpuHistoryDescription));
        OnPropertyChanged(nameof(PowerHistoryDescription));
        OnPropertyChanged(nameof(CoresDescription));
        OnPropertyChanged(nameof(HasFans));
        OnPropertyChanged(nameof(HasProcesses));
        OnPropertyChanged(nameof(HasThermalOrMemoryData));
        OnPropertyChanged(nameof(HasFansOrDiskData));
        OnPropertyChanged(nameof(HasBatteryOrNetworkData));
        OnPropertyChanged(nameof(FanValue));
        OnPropertyChanged(nameof(FanSub));
        OnPropertyChanged(nameof(SensorDiagnostics));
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
            nameof(CombinedPower), nameof(PowerValue), nameof(PowerSub), nameof(CompactSecondaryLabel), nameof(CompactSecondaryValue), nameof(CompactSecondarySub), nameof(CompactSecondaryHealth), nameof(HasCompactSecondary), nameof(HasCompactGpu), nameof(HasCompactBattery), nameof(HasCompactPower), nameof(CpuAverageTemperature), nameof(CpuMaxTemperature),
            nameof(GpuTemperature), nameof(MemoryValue), nameof(MemoryTotal), nameof(MemoryAvailable), nameof(MemoryFree),
            nameof(MemoryPressure), nameof(DiskValue), nameof(DiskFree), nameof(DiskSummary), nameof(NetworkDown),
            nameof(NetworkUp), nameof(BatteryValue), nameof(BatteryState), nameof(OverallLabel), nameof(OverallHealth), nameof(CpuHealth),
            nameof(GpuHealth), nameof(PowerHealth), nameof(MemoryHealth), nameof(DiskHealth), nameof(HasBattery),
            nameof(MotherboardTemperature), nameof(TemperatureStatus),
            nameof(FanValue), nameof(FanSub), nameof(HasCpuSub), nameof(HasCpuAverageTemperature), nameof(HasCpuMaxTemperature),
            nameof(HasGpuUsage), nameof(HasGpuSub), nameof(HasGpuTemperature), nameof(HasGpuData), nameof(HasPowerData), nameof(HasPowerSub), nameof(HasGpuOrPowerData), nameof(HasGpuAndPowerData),
            nameof(HasThermalReadings), nameof(HasMotherboardTemperature), nameof(HasMemoryData), nameof(HasDiskData),
            nameof(HasNetworkData), nameof(HasNetworkAddress), nameof(HasProcesses),
            nameof(HasThermalOrMemoryData), nameof(HasFansOrDiskData), nameof(HasBatteryOrNetworkData), nameof(CanOptimizeMemory),
            nameof(MemoryActionStatus), nameof(HasMemoryActionStatus), nameof(SensorDiagnostics)
        }) OnPropertyChanged(name);
    }

    private IReadOnlyList<string> BuildSensorDiagnostics()
    {
        var diagnostics = new List<string>();
        AddDiagnostic(diagnostics, Status(Snapshot.SensorStatus), Status("Basic Windows metrics"));
        if (!HasCpuUsage) diagnostics.Add(T("CPU usage: unavailable or initializing"));
        if (Snapshot.Timestamp is null) diagnostics.Add(T("No successful current sample"));
        if (HasNetworkData && (!HasNetworkDown || !HasNetworkUp)) diagnostics.Add(T("Network rate: initializing adapter baseline"));

        if (!HasCpuAverageTemperature && !HasCpuMaxTemperature)
            diagnostics.Add(T("CPU temperature: no readable channel"));
        if (!HasGpuTemperature && (HasGpuData || !Snapshot.GpuName.Equals("GPU", StringComparison.OrdinalIgnoreCase)))
            diagnostics.Add(T("GPU temperature: no readable channel ({0})", Status(Snapshot.GpuTemperatureSource)));
        if (!HasMotherboardTemperature)
            diagnostics.Add(T("Motherboard temperature: no readable channel"));
        if (!HasFans)
            diagnostics.Add(Snapshot.IdleFanHeaders > 0 ? T("Fans: none has turned since the app started") : T("Fan RPM: no readable channel"));
        else if (Snapshot.IdleFanHeaders > 0)
            diagnostics.Add(Snapshot.IdleFanHeaders == 1
                ? T("Fans: {0} board connector has not turned since the start; see All Sensors", 1)
                : T("Fans: {0} board connectors have not turned since the start; see All Sensors", Snapshot.IdleFanHeaders));
        if (HasDiskData)
            diagnostics.Add(Snapshot.Sensors.Any(sensor => sensor.DeviceType == "Storage" && sensor.Type is "Temperature" or "Throughput")
                ? T("Drives: temperature and speed are in All Sensors; the app cannot tell which drive holds the system volume")
                : T("Drives: no readable temperature or speed channel"));
        if (!HasMemoryData)
            diagnostics.Add(T("Memory: unavailable"));
        if (!HasNetworkData)
            diagnostics.Add(T("Network adapter: unavailable"));
        if (!HasBattery)
            diagnostics.Add(Snapshot.BatteryUnknown ? T("Battery: Windows cannot tell how full it is") : T("Battery: no battery detected"));
        AddDiagnostic(diagnostics, Status(Snapshot.TemperatureStatus), "");

        return diagnostics
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public string BuildDiagnosticsReport() => DiagnosticsReport.Build(
        Snapshot, InEnglish(BuildSensorDiagnostics), ProjectLinks.Version,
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
        ? T("{0}d {1}h", (int)uptime.TotalDays, uptime.Hours)
        : uptime.TotalHours >= 1 ? T("{0}h {1}m", (int)uptime.TotalHours, uptime.Minutes) : T("{0}m", uptime.Minutes);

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
