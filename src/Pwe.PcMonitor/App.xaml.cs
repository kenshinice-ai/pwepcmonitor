using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Resources;
using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;
using Pwe.PcMonitor.ViewModels;
using Forms = System.Windows.Forms;
using static Pwe.PcMonitor.Services.Localizer;

namespace Pwe.PcMonitor;

public partial class App : System.Windows.Application
{
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _currentTrayIcon;
    private Bitmap? _baseIcon;
    private MainWindow? _window;
    private FloatingWindow? _floatingWindow;
    private MonitorViewModel? _viewModel;
    private AppSettingsService? _settingsService;
    private int _lastIconBucket = -1;
    private HealthState _lastIconHealth = (HealthState)(-1);
    private bool _lastIconLight;
    private AppInstance? _instance;
    private bool _smokeTest;
    private bool _exiting;
    private bool _pressCloses;

    public App()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            AppDiagnostics.Write("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
            if (_smokeTest) { Shutdown(1); return; }
            ShowFailure(T("The dashboard encountered an unexpected error. Details were saved to the local diagnostic log."));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception) AppDiagnostics.Write("AppDomain.UnhandledException", exception);
            else AppDiagnostics.Write($"AppDomain.UnhandledException: {args.ExceptionObject}");
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppDiagnostics.Write("TaskScheduler.UnobservedTaskException", args.Exception);
            args.SetObserved();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _smokeTest = e.Args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase);
        var safeMode = e.Args.Contains("--safe-mode", StringComparer.OrdinalIgnoreCase);
        var background = e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase);
        if (!_smokeTest)
        {
            // Before a new log starts: a second launch must not move the running copy's log away.
            var restarted = e.Args.Contains(SensorAccessService.AfterRestartArgument, StringComparer.OrdinalIgnoreCase);
            _instance = AppInstance.Claim(AppInstance.DefaultName, restarted ? TimeSpan.FromSeconds(20) : TimeSpan.Zero);
            if (_instance is null)
            {
                if (!background) AppInstance.SignalShow(AppInstance.DefaultName);
                Shutdown(0);
                return;
            }
        }
        AppDiagnostics.StartNewLog();
        AppDiagnostics.Write($"Starting PWE PC MONITOR {typeof(App).Assembly.GetName().Version}; safeMode={safeMode}; smokeTest={_smokeTest}");

        try
        {
            if (_smokeTest)
            {
                _ = RunSmokeTestAsync(safeMode);
                return;
            }
            StartupService.RepairEntry();
            MemoryOptimizer.StartForegroundTracking();
            ThemeManager.StartFollowingSystem();
            _settingsService = new AppSettingsService();
            _viewModel = new MonitorViewModel(_settingsService, enableEnhancedSensors: !safeMode);
            _window = new MainWindow(_viewModel);
            _window.IsVisibleChanged += (_, change) => { if (change.NewValue is false) ShowTrayHintOnce(); };
            _floatingWindow = new FloatingWindow(_viewModel);
            CreateTrayIcon();
            _viewModel.SnapshotUpdated += ViewModelOnSnapshotUpdated;
            _viewModel.PropertyChanged += (_, change) =>
            {
                // The icon keeps its last colour while nothing new arrives, so its text has to say so.
                if (change.PropertyName == nameof(MonitorViewModel.StaleNotice) && _viewModel.StaleNotice.Length > 0 && !_exiting && _trayIcon is not null)
                    _trayIcon.Text = $"PWE · {_viewModel.StaleNotice}"[..Math.Min(63, 6 + _viewModel.StaleNotice.Length)];
            };
            _viewModel.Start();
            _instance?.Listen(
                show: () => Dispatcher.BeginInvoke(ShowWindow),
                quit: () => Dispatcher.BeginInvoke(ExitApplication));

            if (_viewModel.ShowFloatingWidget) _floatingWindow.ShowWidget();

            if (!background)
            {
                _window.ShowNearTray();
            }
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Startup failed", exception);
            ShowFailure(T("PWE PC MONITOR could not start.") + $"\n\n{exception.GetType().Name}: {exception.Message}\n\n" + T("Diagnostic log:") + $"\n{AppDiagnostics.LogPath}");
            Shutdown(1);
        }
    }

    private async Task RunSmokeTestAsync(bool safeMode)
    {
        try
        {
            // No windows or tray shell in hosted CI. Verify the actual sampler
            // and resource shutdown, not merely that a process remains alive.
            await Task.Run(async () =>
            {
                using (var sampler = new SystemSampler(!safeMode))
                {
                    AppDiagnostics.Write("SMOKE initialized");
                    sampler.Sample();
                    await Task.Delay(250);
                    // The sensors open in the background; the check is about them too.
                    for (var tries = 0; sampler.IsStarting && tries < 180; tries++) await Task.Delay(250);
                    if (sampler.IsStarting) throw new TimeoutException("The hardware layer did not open.");
                    var sample = sampler.Sample();
                    if (sample.Timestamp is null || sample.MemoryTotal == 0 || sample.CpuUsage is null)
                        throw new InvalidOperationException("Basic sample did not contain memory and CPU data.");
                    AppDiagnostics.Write("SMOKE sampled");
                }
                AppDiagnostics.Write("SMOKE stopped");
            });
            Shutdown(0);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("SMOKE failed", exception);
            Shutdown(1);
        }
    }

    private void CreateTrayIcon()
    {
        _baseIcon = LoadBaseIcon();
        _trayIcon = new Forms.NotifyIcon
        {
            Text = "PWE PC MONITOR",
            Visible = true,
            ContextMenuStrip = BuildTrayMenu()
        };
        _trayIcon.MouseDown += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left && _window is not null)
                _pressCloses = PopoverRules.PressCloses(_window.IsVisible, _window.DismissedAt, Environment.TickCount64);
        };
        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) ToggleWindow();
        };
        UpdateTrayIcon(0, HealthState.Calm);
        // The menu may be the very thing that changed the language, so replace it once it has closed.
        Localizer.Current.PropertyChanged += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (_exiting || _trayIcon is null) return;
            var old = _trayIcon.ContextMenuStrip;
            _trayIcon.ContextMenuStrip = BuildTrayMenu();
            old?.Dispose();
        });
    }

    private Forms.ContextMenuStrip BuildTrayMenu()
    {
        var menu = new Forms.ContextMenuStrip
        {
            // Without this column Windows Forms draws no check marks at all.
            ShowCheckMargin = true,
            ShowImageMargin = false,
            Renderer = new TrayMenuRenderer()
        };
        menu.Items.Add(T("Open Dashboard"), null, (_, _) => ShowWindow());
        menu.Items.Add(new Forms.ToolStripSeparator());

        var refresh = new Forms.ToolStripMenuItem(T("Refresh Every")) { Name = "refresh" };
        foreach (var seconds in new[] { 1d, 2d, 3d, 5d })
        {
            var item = new Forms.ToolStripMenuItem(seconds == 1 ? T("1 second") : T("{0} seconds", seconds)) { Tag = seconds };
            item.Click += (_, _) => { _viewModel?.SetRefresh((double)item.Tag); RefreshTrayChecks(menu); };
            refresh.DropDownItems.Add(item);
        }
        menu.Items.Add(refresh);

        var theme = new Forms.ToolStripMenuItem(T("Theme")) { Name = "theme" };
        foreach (var value in Enum.GetValues<ThemePreference>())
        {
            var item = new Forms.ToolStripMenuItem(Choices.Name(value)) { Tag = value };
            item.Click += (_, _) => { _viewModel?.SetTheme((ThemePreference)item.Tag); RefreshTrayChecks(menu); };
            theme.DropDownItems.Add(item);
        }
        menu.Items.Add(theme);

        var language = new Forms.ToolStripMenuItem(Choices.LanguageTitle) { Name = "language" };
        foreach (var value in Enum.GetValues<LanguagePreference>())
        {
            var item = new Forms.ToolStripMenuItem(Choices.Name(value)) { Tag = value };
            item.Click += (_, _) => _viewModel?.SetLanguage((LanguagePreference)item.Tag);
            language.DropDownItems.Add(item);
        }
        menu.Items.Add(language);

        var diagnostics = new Forms.ToolStripMenuItem(T("Sensor diagnostics")) { Name = "diagnostics" };
        menu.Items.Add(diagnostics);

        var sensors = new Forms.ToolStripMenuItem(T("Show All Sensors")) { Name = "sensors" };
        sensors.Click += (_, _) => { _viewModel?.ToggleSensors(); RefreshTrayChecks(menu); };
        menu.Items.Add(sensors);

        var floating = new Forms.ToolStripMenuItem(T("Show Floating Widget")) { Name = "floating" };
        floating.Click += (_, _) => ToggleFloatingWindow();
        menu.Items.Add(floating);

        menu.Items.Add(T("Get PawnIO"), null, (_, _) => OpenPawnIoInstaller());
        menu.Items.Add(T("Recheck sensors"), null, (_, _) => RecheckSensors());
        menu.Items.Add(T("Restart with access"), null, (_, _) => RestartAsAdministrator());
        menu.Items.Add(T("Open sensor support guide"), null, (_, _) => OpenSensorGuide());

        var startup = new Forms.ToolStripMenuItem(T("Launch at Login")) { Name = "startup" };
        startup.Click += (_, _) =>
        {
            ToggleStartup();
            RefreshTrayChecks(menu);
        };
        menu.Items.Add(startup);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(T("Version {0} · see all releases", ProjectLinks.Version), null, (_, _) => ProjectLinks.Open(ProjectLinks.Releases));
        menu.Items.Add(T("Quit PWE PC MONITOR"), null, (_, _) => ExitApplication());
        foreach (var item in menu.Items.OfType<Forms.ToolStripMenuItem>())
        {
            if (item.DropDown is not Forms.ToolStripDropDownMenu submenu) continue;
            submenu.ShowCheckMargin = item != diagnostics;
            submenu.ShowImageMargin = false;
        }
        menu.Opening += (_, _) => RefreshTrayChecks(menu);
        return menu;
    }

    private void RefreshTrayChecks(Forms.ContextMenuStrip menu)
    {
        if (_viewModel is null) return;
        foreach (Forms.ToolStripItem root in menu.Items)
        {
            if (root is not Forms.ToolStripMenuItem item) continue;
            if (item.Name == "refresh")
            {
                foreach (Forms.ToolStripMenuItem child in item.DropDownItems)
                    child.Checked = child.Tag is double value && value == _viewModel.RefreshSeconds;
            }
            else if (item.Name == "theme")
            {
                foreach (Forms.ToolStripMenuItem child in item.DropDownItems)
                    child.Checked = child.Tag is ThemePreference value && value == _viewModel.Theme;
            }
            else if (item.Name == "language")
            {
                foreach (Forms.ToolStripMenuItem child in item.DropDownItems)
                    child.Checked = child.Tag is LanguagePreference value && value == _viewModel.Language;
            }
            else if (item.Name == "diagnostics")
            {
                item.DropDownItems.Clear();
                item.DropDownItems.Add(T("Copy diagnostics"), null, (_, _) => CopyDiagnostics());
                item.DropDownItems.Add(new Forms.ToolStripSeparator());
                var diagnostics = _viewModel.SensorDiagnostics;
                if (diagnostics.Count == 0)
                {
                    item.DropDownItems.Add(new Forms.ToolStripMenuItem(T("All displayed channels are readable")) { Enabled = false });
                }
                else
                {
                    foreach (var diagnostic in diagnostics)
                        item.DropDownItems.Add(new Forms.ToolStripMenuItem(diagnostic) { Enabled = false });
                }
            }
            else if (item.Name == "sensors") item.Checked = _viewModel.ShowSensors;
            else if (item.Name == "floating") item.Checked = _viewModel.ShowFloatingWidget;
            else if (item.Name == "startup") item.Checked = StartupService.IsEnabled;
        }
    }

    private void ViewModelOnSnapshotUpdated(object? sender, SystemSnapshot snapshot)
    {
        try
        {
            if (_trayIcon is null) return;
            double? power = snapshot.CpuPowerWatts is null && snapshot.GpuPowerWatts is null
                ? null
                : (snapshot.CpuPowerWatts ?? 0) + (snapshot.GpuPowerWatts ?? 0);
            var temperature = snapshot.CpuTemperatureMax ?? snapshot.CpuTemperature;
            var parts = new List<string> { "PWE" };
            if (snapshot.CpuUsage is double cpu) parts.Add($"CPU {cpu:0}%");
            if (power is double watts) parts.Add($"{watts:0} W");
            if (temperature is > 0) parts.Add($"{temperature:0}°C");
            var text = string.Join(" · ", parts);
            _trayIcon.Text = text[..Math.Min(text.Length, 63)];
            UpdateTrayIcon(snapshot.CpuUsage ?? 0, snapshot.OverallHealth);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Tray update failed", exception);
        }
    }

    private void UpdateTrayIcon(double cpuUsage, HealthState health)
    {
        if (_trayIcon is null || _baseIcon is null) return;
        var bucket = (int)Math.Clamp(Math.Round(cpuUsage / 10), 0, 10);
        var light = ThemeManager.IsTaskbarLight;
        if (bucket == _lastIconBucket && health == _lastIconHealth && light == _lastIconLight) return;
        _lastIconLight = light;
        _lastIconBucket = bucket;
        _lastIconHealth = health;

        using var bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Transparent);
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(_baseIcon, new Rectangle(2, 0, 28, 28));
            var calm = light ? Color.FromArgb(14, 23, 41) : Color.FromArgb(247, 245, 242);
            using var track = new Pen(Color.FromArgb(90, calm), 2);
            var stateColor = health switch
            {
                HealthState.Hot => light ? Color.FromArgb(176, 58, 36) : Color.FromArgb(232, 101, 78),
                HealthState.Warm => light ? Color.FromArgb(161, 98, 7) : Color.FromArgb(245, 179, 53),
                _ => calm
            };
            using var fill = new Pen(stateColor, 2);
            graphics.DrawLine(track, 4, 30, 28, 30);
            graphics.DrawLine(fill, 4f, 30f, (float)(4 + 24 * Math.Max(0.08, cpuUsage / 100)), 30f);
        }

        var handle = bitmap.GetHicon();
        try
        {
            var next = (Icon)Icon.FromHandle(handle).Clone();
            _trayIcon.Icon = next;
            _currentTrayIcon?.Dispose();
            _currentTrayIcon = next;
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static Bitmap LoadBaseIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Resources/AppIcon.png", UriKind.Absolute);
            StreamResourceInfo resource = GetResourceStream(uri) ?? throw new InvalidOperationException("App icon resource is missing.");
            using var stream = resource.Stream;
            using var loaded = new Bitmap(stream);
            return new Bitmap(loaded);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Brand icon unavailable; using the Windows fallback icon", exception);
            return SystemIcons.Application.ToBitmap();
        }
    }

    private static void ShowFailure(string message)
    {
        try
        {
            if (!Environment.UserInteractive) return;
            MessageBox.Show(message, "PWE PC MONITOR", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch
        {
            // A message box is best-effort during process startup.
        }
    }

    private void ToggleWindow()
    {
        if (_exiting) return;
        var closes = _pressCloses || _window?.IsVisible == true;
        _pressCloses = false;
        if (closes) _window?.Hide();
        else _window?.ShowNearTray(Forms.Screen.FromPoint(Forms.Cursor.Position));
    }

    /// <summary>
    /// The first time the dashboard goes away, say where it went: Windows often puts a new icon in the
    /// overflow menu, and then the app looks as if it had quit.
    /// </summary>
    private void ShowTrayHintOnce()
    {
        if (_exiting || _trayIcon is null || _viewModel is null || _viewModel.Settings.TrayHintShown) return;
        _viewModel.MarkTrayHintShown();
        _trayIcon.ShowBalloonTip(8000, T("PWE PC MONITOR is still running"),
            T("Click the PWE wing in the notification area to open it again. It may be behind the arrow. Right-click it to quit."),
            Forms.ToolTipIcon.None);
        _trayIcon.BalloonTipClicked += (_, _) => ShowWindow();
    }

    private void ShowWindow()
    {
        // A signal that arrived just before the exit may still be in the queue.
        if (!_exiting) _window?.ShowNearTray();
    }

    public void ToggleFloatingWindow()
    {
        if (_exiting || _viewModel is null || _floatingWindow is null) return;
        _viewModel.ToggleFloatingWidget();
        if (_viewModel.ShowFloatingWidget) _floatingWindow.ShowWidget();
        else _floatingWindow.HideWidget();
    }

    public void RestartAsAdministrator()
    {
        if (SensorAccessService.IsElevated)
        {
            MessageBox.Show(T("PWE PC MONITOR already has administrator access."), "PWE PC MONITOR", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        switch (SensorAccessService.TryRestartElevated())
        {
            case ElevatedRestart.Started: ExitApplication(); break;
            case ElevatedRestart.Failed: ShowFailure(T("Windows could not restart the app with administrator access. Details are in the local diagnostic log.")); break;
            // Saying no to the Windows prompt is an answer, not an error.
        }
    }

    public void OpenSensorGuide()
    {
        if (!SensorAccessService.OpenGuide()) ShowFailure(T("The sensor support guide could not be opened."));
    }

    public void OpenPawnIoInstaller()
    {
        if (!SensorAccessService.OpenInstaller()) ShowFailure(T("The official PawnIO installer could not be opened."));
    }

    public void ToggleStartup()
    {
        var state = StartupService.State;
        if (state == StartupState.OffInWindows)
        {
            // The person said no in Windows, so only Windows may turn it back on.
            MessageBox.Show(
                T("Launch at Login is switched off in Windows. Turn it on in Windows Settings → Apps → Startup, or in Task Manager → Startup apps."),
                "PWE PC MONITOR", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!StartupService.SetEnabled(state != StartupState.On))
            ShowFailure(T("Launch at Login could not be changed. Details are in the local diagnostic log."));
    }

    public void CopyDiagnostics()
    {
        if (_viewModel is null) return;
        try
        {
            System.Windows.Clipboard.SetDataObject(_viewModel.BuildDiagnosticsReport(), copy: true);
            _trayIcon?.ShowBalloonTip(5000, T("Diagnostics copied"),
                T("Paste them into your report. They hold no PC name, user name or address."), Forms.ToolTipIcon.None);
        }
        catch (Exception exception)
        {
            // Another program may be holding the clipboard.
            AppDiagnostics.Write("Diagnostics could not be copied", exception);
            ShowFailure(T("The diagnostics could not be copied. Try again in a moment."));
        }
    }

    public void RecheckSensors()
    {
        _viewModel?.RecheckSensors();
    }

    public async void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true; // Also keeps the hint about the notification area away.
        // Closing the hardware can take seconds. Take away everything that could reopen a window
        // before the windows go: a closed one cannot be shown again.
        _instance?.StopListening();
        if (_trayIcon is not null) _trayIcon.Visible = false;
        _window?.AllowClose();
        _window?.Close();
        _floatingWindow?.AllowClose();
        _floatingWindow?.Close();
        if (_viewModel is not null)
        {
            _viewModel.SnapshotUpdated -= ViewModelOnSnapshotUpdated;
            try { await _viewModel.DisposeAsync(); }
            catch (Exception exception) { AppDiagnostics.Write("Sampler shutdown failed", exception); }
        }
        MemoryOptimizer.StopForegroundTracking();
        ThemeManager.StopFollowingSystem();
        _trayIcon?.Dispose();
        _currentTrayIcon?.Dispose();
        _baseIcon?.Dispose();
        Shutdown();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
