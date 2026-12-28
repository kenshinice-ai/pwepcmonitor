using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Data;
using Forms = System.Windows.Forms;
using static Pwe.PcMonitor.Services.Localizer;
using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;
using Pwe.PcMonitor.ViewModels;

namespace Pwe.PcMonitor;

public partial class MainWindow : Window
{
    private readonly MonitorViewModel _viewModel;
    private bool _allowClose;
    private bool _asking;
    private ContextMenu? _settingsMenu;

    public MainWindow(MonitorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        SetBinding(LanguageProperty, new Binding(nameof(Localizer.Tag)) { Source = Current, ConverterCulture = System.Globalization.CultureInfo.InvariantCulture });
        SetRefreshSelection(viewModel.RefreshSeconds);
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) _viewModel.DashboardClosed(); };
    }

    /// <param name="screen">Where the person clicked the icon. Without it, the main screen.</param>
    public void ShowNearTray(Forms.Screen? screen = null)
    {
        var workArea = (screen ?? Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0]).WorkingArea;
        Place(workArea);
        if (!IsVisible) Show();
        WindowState = WindowState.Normal;
        Place(workArea);
        Activate();
    }

    // Screen pixels, as in FloatingWindow: a WPF unit differs between monitors with different scaling.
    private void Place(System.Drawing.Rectangle workArea)
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        var monitor = MonitorFromPoint(new NativePoint { X = workArea.Left + workArea.Width / 2, Y = workArea.Top + workArea.Height / 2 }, 2);
        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96d : 1;
        var target = PopoverRules.Place(new PixelRect(workArea.Left, workArea.Top, workArea.Width, workArea.Height), scale);
        const uint noOrderNoActivate = 0x0004 | 0x0010;
        // Moving to a monitor with another scale makes Windows suggest a new size, so size it once it is there.
        SetWindowPos(handle, IntPtr.Zero, target.Left, target.Top, target.Width, target.Height, noOrderNoActivate);
        SetWindowPos(handle, IntPtr.Zero, target.Left, target.Top, target.Width, target.Height, noOrderNoActivate);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint fallback);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    /// <summary>When the dashboard last closed because the person went elsewhere (Environment.TickCount64).</summary>
    public long? DismissedAt { get; private set; }

    private void Dismiss()
    {
        DismissedAt = Environment.TickCount64;
        Hide();
    }

    public void AllowClose() => _allowClose = true;

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        Hide();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Hide();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        // The dashboard is a tray popover: clicking the desktop or another
        // window should dismiss it. The settings menu owns focus briefly, so
        // defer the check and keep the popover alive until that menu closes.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            if (IsVisible && !IsActive && !_asking && _settingsMenu?.IsOpen != true) Dismiss();
        }));
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string value } && double.TryParse(value, out var seconds))
        {
            _viewModel.SetRefresh(seconds);
            SetRefreshSelection(seconds);
        }
    }

    private void SetRefreshSelection(double seconds)
    {
        Refresh1.IsChecked = seconds == 1;
        Refresh2.IsChecked = seconds == 2;
        Refresh3.IsChecked = seconds == 3;
        Refresh5.IsChecked = seconds == 5;
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        menu.Items.Add(CreateThemeMenu());
        menu.Items.Add(CreateLanguageMenu());
        menu.Items.Add(CreateDiagnosticsMenu());
        menu.Items.Add(CreateCheckedItem(T("Show All Sensors"), _viewModel.ShowSensors, () => _viewModel.ToggleSensors()));
        menu.Items.Add(CreateCheckedItem(T("Show Floating Widget"), _viewModel.ShowFloatingWidget, () => ((App)Application.Current).ToggleFloatingWindow()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateCheckedItem(T("Launch at Login"), StartupService.IsEnabled, ((App)Application.Current).ToggleStartup));
        var optimizeMemory = CreateActionItem(T("Optimize memory"), () => _ = ConfirmAndOptimizeMemoryAsync());
        optimizeMemory.IsEnabled = _viewModel.CanOptimizeMemory;
        menu.Items.Add(optimizeMemory);
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateActionItem(T("Get PawnIO"), ((App)Application.Current).OpenPawnIoInstaller));
        menu.Items.Add(CreateActionItem(T("Recheck sensors"), ((App)Application.Current).RecheckSensors));
        menu.Items.Add(CreateActionItem(T("Restart with access"), ((App)Application.Current).RestartAsAdministrator));
        menu.Items.Add(CreateActionItem(T("Open sensor support guide"), ((App)Application.Current).OpenSensorGuide));
        menu.Items.Add(new Separator());
        // The app's "About": the only place it mentions support. See ProjectLinks.
        menu.Items.Add(CreateVersionItem());
        menu.Items.Add(CreateActionItem(T("Source code on GitHub"), () => ProjectLinks.Open(ProjectLinks.Repository)));
        menu.Items.Add(CreateActionItem(T("Support PWE…"), () => ProjectLinks.Open(ProjectLinks.Support)));
        menu.Items.Add(new Separator());
        var hide = new System.Windows.Controls.MenuItem { Header = T("Hide Dashboard") };
        hide.Click += (_, _) => Hide();
        menu.Items.Add(hide);
        var quit = new System.Windows.Controls.MenuItem { Header = T("Quit PWE PC MONITOR") };
        quit.Click += (_, _) => ((App)System.Windows.Application.Current).ExitApplication();
        menu.Items.Add(quit);
        menu.PlacementTarget = SettingsButton;
        _settingsMenu = menu;
        menu.Closed += (_, _) =>
        {
            _settingsMenu = null;
            if (IsVisible && !IsActive && !_asking) Dismiss();
        };
        menu.IsOpen = true;
    }

    private System.Windows.Controls.MenuItem CreateDiagnosticsMenu()
    {
        var root = new System.Windows.Controls.MenuItem { Header = T("Sensor diagnostics") };
        root.Items.Add(CreateActionItem(T("Copy diagnostics"), ((App)Application.Current).CopyDiagnostics));
        root.Items.Add(new Separator());
        var diagnostics = _viewModel.SensorDiagnostics;
        if (diagnostics.Count == 0)
        {
            root.Items.Add(new System.Windows.Controls.MenuItem
            {
                Header = T("All displayed channels are readable"),
                IsEnabled = false
            });
            return root;
        }

        foreach (var diagnostic in diagnostics)
        {
            root.Items.Add(new System.Windows.Controls.MenuItem
            {
                Header = diagnostic,
                IsEnabled = false,
                ToolTip = diagnostic
            });
        }
        return root;
    }

    /// <summary>The app never looks for updates by itself, so this is the way to find one.</summary>
    private static System.Windows.Controls.MenuItem CreateVersionItem()
    {
        var item = CreateActionItem(T("Version {0} · see all releases", ProjectLinks.Version), () => ProjectLinks.Open(ProjectLinks.Releases));
        item.ToolTip = T("Opens the download page in your browser. The app does not check for updates by itself.");
        return item;
    }

    private System.Windows.Controls.MenuItem CreateThemeMenu()
    {
        var root = new System.Windows.Controls.MenuItem { Header = T("Theme") };
        foreach (var theme in Enum.GetValues<ThemePreference>())
        {
            var item = new System.Windows.Controls.MenuItem { Header = Choices.Name(theme), IsCheckable = true, IsChecked = _viewModel.Theme == theme, Tag = theme };
            item.Click += (_, _) => _viewModel.SetTheme((ThemePreference)item.Tag);
            root.Items.Add(item);
        }
        return root;
    }

    private System.Windows.Controls.MenuItem CreateLanguageMenu()
    {
        var root = new System.Windows.Controls.MenuItem { Header = Choices.LanguageTitle };
        foreach (var language in Enum.GetValues<LanguagePreference>())
            root.Items.Add(CreateCheckedItem(Choices.Name(language), _viewModel.Language == language, () => _viewModel.SetLanguage(language)));
        return root;
    }

    private static System.Windows.Controls.MenuItem CreateCheckedItem(string title, bool value, Action action)
    {
        var item = new System.Windows.Controls.MenuItem { Header = title, IsCheckable = true, IsChecked = value };
        item.Click += (_, _) => action();
        return item;
    }

    private static System.Windows.Controls.MenuItem CreateActionItem(string title, Action action)
    {
        var item = new System.Windows.Controls.MenuItem { Header = title };
        item.Click += (_, _) => action();
        return item;
    }

    private void RestartElevated_Click(object sender, RoutedEventArgs e) =>
        ((App)Application.Current).RestartAsAdministrator();

    private void PawnIoInstaller_Click(object sender, RoutedEventArgs e) =>
        ((App)Application.Current).OpenPawnIoInstaller();

    private void RecheckSensors_Click(object sender, RoutedEventArgs e) =>
        ((App)Application.Current).RecheckSensors();

    private async void OptimizeMemory_Click(object sender, RoutedEventArgs e) =>
        await ConfirmAndOptimizeMemoryAsync();

    private async Task ConfirmAndOptimizeMemoryAsync()
    {
        if (_asking || !_viewModel.CanOptimizeMemory) return;

        // The question takes the focus. The dashboard stays, because the answer appears on its MEMORY card.
        _asking = true;
        bool confirmed;
        try { confirmed = MemoryTrimQuestion.Ask(this); }
        finally { _asking = false; }
        Activate();
        if (!confirmed) return;

        await _viewModel.OptimizeMemoryAsync();
    }
}
