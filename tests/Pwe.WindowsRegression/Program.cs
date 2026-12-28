using System.Reflection;
using System.IO;
using System.Xml.Linq;
using System.Windows.Markup;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pwe.PcMonitor.Controls;
using Pwe.PcMonitor;
using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;
using Pwe.PcMonitor.ViewModels;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // Reuse the production resources without starting the production App.
        var source = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "AppResources.xaml"));
        foreach (var element in source.Descendants().Where(element => element.Name.NamespaceName == "clr-namespace:Pwe.PcMonitor.Converters"))
            element.Name = XName.Get(element.Name.LocalName, "clr-namespace:Pwe.PcMonitor.Converters;assembly=PwePcMonitor");
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var resources = new XElement(presentation + "ResourceDictionary",
            new XAttribute(XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml"),
            new XAttribute(XNamespace.Xmlns + "converters", "clr-namespace:Pwe.PcMonitor.Converters;assembly=PwePcMonitor"),
            source.Root!.Element(presentation + "Application.Resources")!.Elements());
        app.Resources = (ResourceDictionary)XamlReader.Parse(resources.ToString());
        var settingsFolder = Directory.CreateTempSubdirectory("pwe-regression-").FullName;
        var vm = new MonitorViewModel(new AppSettingsService(settingsFolder), false);
        var apply = typeof(MonitorViewModel).GetMethod("ApplySnapshot", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var count = 0;
        void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException(name);
            count++;
            Console.WriteLine($"PASS {name}");
        }
        foreach (var gpu in new[] { false, true })
        foreach (var battery in new[] { false, true })
        foreach (var power in new[] { false, true })
        {
            apply.Invoke(vm, [new SystemSnapshot { GpuUsage = gpu ? 10 : null, HasBattery = battery, CpuPowerWatts = power ? 350 : null }]);
            Check(vm.CompactSecondaryLabel == (gpu ? "GPU" : battery ? "BAT" : power ? "POWER" : ""), "Compact metric selection");
            Check(vm.CompactSecondaryHealth == (!gpu && !battery && power ? HealthState.Hot : HealthState.Calm), "Compact metric health follows value");
        }
        apply.Invoke(vm, [new SystemSnapshot { CpuUsage = 50, GpuUsage = 30 }]);
        apply.Invoke(vm, [new SystemSnapshot()]);
        Check(!vm.HasCpuData && vm.CpuValue == "", "Unavailable CPU hidden");
        Check(double.IsNaN(vm.CpuHistory.Last()) && double.IsNaN(vm.GpuHistory.Last()), "History gaps are not zeros");
        apply.Invoke(vm, [new SystemSnapshot { CpuUsage = 0 }]);
        Check(vm.HasCpuUsage && vm.CpuValue == "0%", "Recovered zero CPU visible");
        apply.Invoke(vm, [new SystemSnapshot { Timestamp = DateTimeOffset.Now, GpuTemperature = 50, TemperatureStatus = "CPU temperature unavailable · try administrator access" }]);
        Check(vm.NeedsElevation && !vm.NeedsPawnIo && vm.HasThermalCard, "Missing CPU temperature offers the elevated restart");
        apply.Invoke(vm, [new SystemSnapshot { Timestamp = DateTimeOffset.Now, TemperatureStatus = "CPU/GPU temperatures unavailable · PawnIO may be required; administrator mode alone is not enough" }]);
        Check(vm.NeedsPawnIo && !vm.NeedsElevation, "Missing driver offers PawnIO, not a restart that would not help");
        apply.Invoke(vm, [new SystemSnapshot { Timestamp = DateTimeOffset.Now, CpuTemperature = 60, CpuTemperatureMax = 60, TemperatureStatus = "try administrator access" }]);
        Check(!vm.HasCpuTemperatureHint, "No hint once the CPU temperature reads");
        // The answer to a recheck comes with the first readings taken after it, not with older ones.
        typeof(MonitorViewModel).GetField("_pendingRecheck", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vm, 3);
        apply.Invoke(vm, [new SystemSnapshot { Timestamp = DateTimeOffset.Now, HardwareGeneration = 2, TemperatureStatus = "PawnIO may be required" }]);
        Check(!vm.HasRecheckStatus, "Readings from before the recheck do not answer it");
        apply.Invoke(vm, [new SystemSnapshot { Timestamp = DateTimeOffset.Now, HardwareGeneration = 3, TemperatureStatus = "try administrator access" }]);
        Check(vm.RecheckStatus.Contains("One step left"), "A recheck that finds PawnIO names the next step");
        var taken = DateTimeOffset.Now;
        apply.Invoke(vm, [new SystemSnapshot { Timestamp = taken, CpuUsage = 5 }]);
        vm.CheckAge(taken.AddSeconds(30));
        Check(vm.MachineSummary.StartsWith("Readings are 30 s old"), "A stuck driver is shown in the header");
        apply.Invoke(vm, [new SystemSnapshot { Timestamp = DateTimeOffset.Now, CpuUsage = 5 }]);
        Check(vm.StaleNotice == "", "Fresh readings clear the notice");
        apply.Invoke(vm, [new SystemSnapshot { Fans = [new FanReading("CPU Fan", 800), new FanReading("GPU Fan", 1900), new FanReading("Pump", null, 60)] }]);
        Check(vm.FanValue == "1900 rpm" && vm.FanSub == "fastest of 3", "The widget shows the fastest fan");
        foreach (var (size, header) in new[] { (8, "8 GB"), (16, "16 GB"), (32, "32 GB"), (64, "64 GB") })
            Check(MonitorViewModel.FormatBytes((ulong)size << 30, oneDecimal: false) == header, $"{size} GB of memory reads {header}");
        Check(MonitorViewModel.FormatBytes(512_110_190_592) == "477 GB", "A 512 GB drive reads as in Explorer");
        Check(MonitorViewModel.FormatRate(12_500_000) == "12.5 MB/s", "Transfer rates stay decimal");
        Check(vm.CpuHistoryDescription.StartsWith("CPU load, now 5%"), $"A screen reader hears the history ({vm.CpuHistoryDescription})");
        foreach (var (threads, columns) in new[] { (4, 8), (12, 12), (16, 16), (24, 12), (32, 16) })
        {
            apply.Invoke(vm, [new SystemSnapshot { Cores = Enumerable.Range(1, threads).Select(i => new CoreReading($"Core {i}", 10, null)).ToArray() }]);
            Check(vm.CoreColumns == columns, $"{threads} threads fill even rows");
        }
        // U14: one question to Windows must know at least what opening every process knows.
        var all = new ProcessReader().Read();
        var opened = ProcessReader.ReadOneByOne();
        var self = all.FirstOrDefault(item => item.Id == Environment.ProcessId);
        var reference = opened.First(item => item.Id == Environment.ProcessId);
        Console.WriteLine($"PROCESSES {all.Count} in one call, {opened.Count} one by one");
        Check(all.Count >= opened.Count - 3, "The list holds the processes that cannot be opened");
        Check(self.Name == reference.Name && self.Created == reference.Created, $"Name and start time match .NET ({self.Name})");
        Check(Math.Abs(self.Cpu - reference.Cpu) < 3 * TimeSpan.TicksPerSecond && self.WorkingSet > reference.WorkingSet / 2 && self.WorkingSet < reference.WorkingSet * 2, $"Processor time and memory match .NET ({self.Cpu} and {reference.Cpu}, {self.WorkingSet} and {reference.WorkingSet})");
        Check(all.Any(item => item.Id == 4 && item.Name == "System") && all.Any(item => item.Name == "csrss"), "Protected system processes have names");
        var widget = new FloatingWindow(vm);
        typeof(FloatingWindow).GetMethod("SetDetailOpen", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(widget, [true]);
        var popup = (Popup)widget.FindName("DetailPopup");
        Check(!popup.IsOpen, "Hidden widget cannot open popup");
        widget.HideWidget();
        Check(!popup.IsOpen, "Hide resets popup");

        System.Drawing.Rectangle Bounds(Window window)
        {
            object[] arguments = [new System.Windows.Interop.WindowInteropHelper(window).Handle, null!];
            typeof(FloatingWindow).GetMethod("GetWindowRect", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, arguments);
            int Edge(string name) => (int)arguments[1].GetType().GetField(name)!.GetValue(arguments[1])!;
            return System.Drawing.Rectangle.FromLTRB(Edge("Left"), Edge("Top"), Edge("Right"), Edge("Bottom"));
        }
        widget.ShowWidget();
        widget.Left -= 120;
        widget.Top += 90;
        var dropped = Bounds(widget);
        typeof(FloatingWindow).GetMethod("SavePosition", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(widget, null);
        var next = new MonitorViewModel(new AppSettingsService(settingsFolder), false);
        apply.Invoke(next, [vm.Snapshot]);
        var reopened = new FloatingWindow(next);
        reopened.ShowWidget();
        Check(Bounds(reopened).Right == dropped.Right && Bounds(reopened).Top == dropped.Top, $"Widget returns to where it was left ({dropped} and {Bounds(reopened)})");
        next.SaveWidgetPosition(-90000, -90000);
        reopened.ShowWidget();
        Check(Bounds(reopened).Left > -30000 && Bounds(reopened).Top > -30000, "A place on a missing monitor is not used");
        reopened.AllowClose();
        reopened.Close();
        widget.HideWidget();

        var dashboard = new MainWindow(vm);
        dashboard.ShowNearTray();
        var screen = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        Check(screen.Contains(Bounds(dashboard)), $"The whole dashboard is on the screen ({Bounds(dashboard)} in {screen})");
        apply.Invoke(vm, [DemoSnapshot()]);
        foreach (var language in new[] { LanguagePreference.English, LanguagePreference.Chinese })
        {
            vm.SetLanguage(language);
            Pump(app, TimeSpan.FromMilliseconds(150));
            var texts = Texts(dashboard).ToArray();
            Check(texts.Any(text => text.Text == (language == LanguagePreference.Chinese ? "整理内存" : "Optimize memory")), $"The open dashboard changes to {language}");
            var cut = texts.Where(IsCut).Select(text => text.Text).ToArray();
            dashboard.UpdateLayout();
            Check(cut.Length == 0, $"No text is cut off in {language}: {string.Join(" | ", cut)}");
            Save((FrameworkElement)dashboard.Content, $"artifacts/widget-dashboard-{language}.png");
        }
        Check(vm.OverallLabel == "偏高 · CPU 82°" && vm.MachineSummary.EndsWith("已开机 3 天 4 小时"), $"Values stand in the Chinese sentence ({vm.OverallLabel}, {vm.MachineSummary})");
        Check(vm.BuildDiagnosticsReport().Contains("Battery: no battery detected"), "The copied diagnostics stay in English");
        vm.SetLanguage(LanguagePreference.English);
        dashboard.AllowClose();
        dashboard.Close();

        ThemeManager.StartFollowingSystem();
        ThemeManager.StartFollowingSystem();
        ThemeManager.StopFollowingSystem();
        Check(true, "System appearance listener starts and stops safely");
        var palette = typeof(ThemeManager).GetMethod("ApplyPalette", BindingFlags.NonPublic | BindingFlags.Static)!;
        palette.Invoke(null, [true, false, false]);
        Check(((SolidColorBrush)app.Resources["WidgetSurfaceBrush"]).Color.A == 255, "Transparency disabled means opaque widget");
        palette.Invoke(null, [true, true, true]);
        Check(((SolidColorBrush)app.Resources["TextBrush"]).Color == SystemColors.WindowTextColor, "High contrast uses system text");
        Check(((SolidColorBrush)app.Resources["WidgetSurfaceBrush"]).Color == SystemColors.WindowColor, "High contrast uses opaque system surface");
        Check(((SolidColorBrush)app.Resources["HotBrush"]).Color != ((SolidColorBrush)app.Resources["TextBrush"]).Color, "High contrast keeps HOT apart from other text");
        palette.Invoke(null, [true, false, true]);
        Check(((SolidColorBrush)app.Resources["WidgetSurfaceBrush"]).Color.A < 255, "Transparency returns when enabled");

        // U3: the tray menu must be readable in both themes, and show what is switched on.
        foreach (var dark in new[] { true, false })
        {
            palette.Invoke(null, [dark, false, false]);
            using var menu = new System.Windows.Forms.ContextMenuStrip { ShowCheckMargin = true, ShowImageMargin = false, Renderer = new TrayMenuRenderer() };
            var item = new System.Windows.Forms.ToolStripMenuItem("Show Floating Widget");
            menu.Items.Add(item);
            menu.CreateControl();
            menu.PerformLayout();
            var off = Paint(menu);
            item.Checked = true;
            var on = Paint(menu);
            Check(off.Contrast > 100, $"Tray menu text stands out ({(dark ? "dark" : "light")}, {off.Contrast:0})");
            Check(on.Ink > off.Ink + 5, $"A check mark is drawn ({(dark ? "dark" : "light")}, {off.Ink} to {on.Ink} pixels)");
        }

        var animated = new Border { Opacity = 0.35 };
        var fade = new ReversibleFade(animated);
        var obsoleteCompletion = false;
        fade.To(false, true, () => obsoleteCompletion = true);
        Check(Math.Abs(animated.Opacity - 0.35) < 0.02, "Fade starts from displayed value");
        fade.To(true, false);
        Pump(app, TimeSpan.FromMilliseconds(250));
        Check(animated.Opacity == 1 && !obsoleteCompletion, "Reversal invalidates old close callback");
        fade.To(false, false);
        Check(animated.Opacity == 0, "Reduced motion settles immediately");

        apply.Invoke(vm, [new SystemSnapshot
        {
            Timestamp = DateTimeOffset.Now, MachineName = "PWE DEMO", ProcessorName = "Illustrative Windows PC",
            CpuUsage = 7, CpuClockMhz = 2310, CpuTemperature = 63, GpuUsage = 1,
            MemoryTotal = 8_000_000_000, MemoryAvailable = 2_100_000_000,
            DiskTotal = 256_000_000_000, DiskFree = 65_000_000_000, HasBattery = true, BatteryPercent = 100
        }]);
        var compact = (FrameworkElement)widget.FindName("CompactSurface");
        var detail = (FrameworkElement)widget.FindName("DetailSurface");
        // Render controls without a hidden Window imposing its previous layout.
        ((Panel)compact.Parent).Children.Remove(compact);
        popup.Child = null;
        compact.DataContext = vm;
        detail.DataContext = vm;
        detail.Opacity = 1;
        Directory.CreateDirectory("artifacts");
        var fullWidth = Capture(compact, "artifacts/widget-compact-dark.png");
        Capture(detail, "artifacts/widget-detail-dark.png");
        Check(fullWidth > 240 && fullWidth < 290, "Compact full-metric width stays small");
        ThemeManager.Apply(ThemePreference.Light);
        Capture(detail, "artifacts/widget-detail-light.png");
        apply.Invoke(vm, [new SystemSnapshot { CpuUsage = 7 }]);
        var sparseWidth = Capture(compact, "artifacts/widget-compact-sparse.png");
        Check(sparseWidth < fullWidth - 60, $"Unsupported metrics shrink compact width ({fullWidth} to {sparseWidth})");
        ThemeManager.Apply(vm.Theme);
        widget.AllowClose();
        widget.Close();
        vm.DisposeAsync().GetAwaiter().GetResult(); // No sampling task was started.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var running = new MonitorViewModel(new AppSettingsService(settingsFolder), false);
            running.Start();
            var stopped = running.DisposeAsync().AsTask();
            var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            timeout.Tick += (_, _) => frame.Continue = false;
            timeout.Start();
            stopped.ContinueWith(_ => app.Dispatcher.BeginInvoke(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            Check(stopped.IsCompletedSuccessfully, "Exit waits for sampling without blocking Dispatcher");
        }
        Console.WriteLine($"{count} Windows regression checks passed.");
    }

    /// <summary>How far the strongest pixel is from the menu's background, and how many pixels are drawn on.</summary>
    private static (double Contrast, int Ink) Paint(System.Windows.Forms.ContextMenuStrip menu)
    {
        using var bitmap = new System.Drawing.Bitmap(menu.Width, menu.Height);
        menu.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, menu.Width, menu.Height));
        var background = bitmap.GetPixel(menu.Width - 6, menu.Height / 2).GetBrightness();
        var strongest = 0d;
        var ink = 0;
        for (var x = 3; x < menu.Width - 3; x++)
            for (var y = 4; y < menu.Height - 4; y++)
            {
                var distance = Math.Abs(bitmap.GetPixel(x, y).GetBrightness() - background) * 255;
                strongest = Math.Max(strongest, distance);
                if (distance > 80) ink++;
            }
        return (strongest, ink);
    }

    private static SystemSnapshot DemoSnapshot() => new()
    {
        Timestamp = DateTimeOffset.Now, MachineName = "PWE-DEMO", ProcessorName = "AMD Ryzen 9 5900HX with Radeon Graphics", Uptime = new TimeSpan(3, 4, 5, 0),
        CpuUsage = 37, CpuClockMhz = 4120, CpuTemperature = 78, CpuTemperatureMax = 82, CpuPowerWatts = 54,
        GpuUsage = 24, GpuClockMhz = 1605, GpuTemperature = 61, GpuPowerWatts = 88, MotherboardTemperature = 41,
        MemoryTotal = 32UL << 30, MemoryAvailable = 17UL << 30, DiskName = "C: · Windows", DiskTotal = 1000L << 30, DiskFree = 412L << 30,
        NetworkName = "Wi-Fi", IpAddress = "192.168.1.20", NetworkDownBytesPerSecond = 12_500_000, NetworkUpBytesPerSecond = 830_000,
        Cores = Enumerable.Range(1, 16).Select(i => new CoreReading($"CPU Core #{i}", 10 + i * 5 % 80, 4100)).ToArray(),
        Fans = [new FanReading("CPU Fan", 1240), new FanReading("GPU Fan", 1650)],
        Processes = [new ProcessReading("chrome", 6.4, 900L << 20), new ProcessReading("Lightroom", 4.1, 2100L << 20)]
    };

    private static IEnumerable<TextBlock> Texts(DependencyObject node)
    {
        if (node is TextBlock { IsVisible: true, Text.Length: > 0 } text) yield return text;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var found in Texts(VisualTreeHelper.GetChild(node, i))) yield return found;
    }

    private static bool IsCut(TextBlock text)
    {
        if (text.TextWrapping != TextWrapping.NoWrap) return false;
        // The same element without a limit, because a copy would lose the inherited text settings.
        var shown = text.ActualWidth;
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var needed = text.DesiredSize.Width - text.Margin.Left - text.Margin.Right;
        text.InvalidateMeasure();
        if (needed > shown + 1) return true;
        // Inside a row of its own width a text is never too wide, but the row may run out of its card.
        for (DependencyObject? node = text; node is not null; node = VisualTreeHelper.GetParent(node))
            if (node is Border { Padding.Right: >= 14, CornerRadius.TopLeft: 10 } card)
                return text.TranslatePoint(new Point(shown, 0), card).X > card.ActualWidth - card.Padding.Right + 1;
        return false;
    }

    private static void Save(FrameworkElement element, string path)
    {
        Directory.CreateDirectory("artifacts");
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        encoder.Save(output);
    }

    private static void Pump(Application app, TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static double Capture(FrameworkElement element, string path)
    {
        // A presentation source is required for WPF's visibility/layout coercion.
        // Give each capture an auto-sized host instead of reusing a hidden window.
        var host = new Window
        {
            Content = element, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, ShowActivated = false
        };
        host.Show();
        try
        {
        element.Dispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
        Pump(Application.Current, TimeSpan.FromMilliseconds(50));
        // Data changed while this reusable control had no presentation parent.
        // Its child is current, but the detached root may retain its old measure.
        element.InvalidateMeasure();
        host.UpdateLayout();
        Console.WriteLine($"RENDER {path}: host={host.ActualWidth}, element={element.ActualWidth}, desired={element.DesiredSize.Width}");
        LogLayout(element);
        foreach (var cut in Texts(element).Where(IsCut).ToArray()) Console.WriteLine($"CUT {path}: {cut.Text}");
        host.UpdateLayout();
        Save(element, path);
        return element.ActualWidth;
        }
        finally
        {
            host.Content = null;
            host.Close();
        }
    }

    private static void LogLayout(DependencyObject node, int depth = 0)
    {
        if (node is FrameworkElement e && depth < 4)
            Console.WriteLine($"LAYOUT {depth} {e.GetType().Name} {e.Visibility}: actual={e.ActualWidth}, desired={e.DesiredSize.Width}, width={e.Width}, min={e.MinWidth}");
        if (depth >= 3) return;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            LogLayout(VisualTreeHelper.GetChild(node, i), depth + 1);
    }

}
