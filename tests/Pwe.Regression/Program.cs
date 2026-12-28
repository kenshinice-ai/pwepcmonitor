using Pwe.PcMonitor.Models;
using Pwe.PcMonitor.Services;

var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
    Console.WriteLine($"PASS {name}");
}

var cpu = new CpuCounterBaseline();
Check(cpu.Read(100, 200, 100) is null, "CPU first reading initializes baseline");
Check(cpu.Read(150, 300, 100) == 50, "CPU interval usage");
Check(cpu.Read(150, 300, 100) is null, "CPU no counter progress is unknown");
Check(cpu.Read(1, 2, 3) is null, "CPU rollback resets baseline");
cpu.Reset();
Check(cpu.Read(10, 20, 30) is null, "CPU failure reset requires warmup");

var network = new NetworkCounterBaseline();
var at = DateTimeOffset.UtcNow;
Check(network.Read("A", 0, 0, at).Down is null, "Network first reading unknown");
Check(network.Read("A", 200, 100, at.AddSeconds(2)) == (100d, 50d), "Network zero baseline is valid");
Check(network.Read("B", 1000000, 1000000, at.AddSeconds(4)).Down is null, "Network switch cannot spike");
Check(network.Read("B", 1000000, 1000000, at.AddSeconds(6)) == (0d, 0d), "Real idle network is zero");
Check(network.Read("B", 1, 1, at.AddSeconds(8)).Down is null, "Network rollback unknown");
network.Reset();
Check(network.Read("B", 100, 100, at.AddSeconds(10)).Up is null, "Reconnect warms up");

GpuTemperatureReading Reading(string name, double value, string id = "adapter/0") =>
    new(GpuVendor.Nvidia, "Same GPU", name, value, id);
double? Resolve(params GpuTemperatureReading[] values) => GpuTemperatureProvider.Resolve(values, [GpuVendor.Nvidia]).Temperature;
Check(Resolve() is null, "No GPU temperature stays missing");
foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 170, -30 })
    Check(Resolve(Reading("GPU Core", value)) is null, $"Invalid temperature rejected: {value}");
foreach (var name in new[] { "GPU Hot Spot", "GPU Hotspot", "GPU Memory Junction", "GPU Board", "GPU Power" })
    Check(Resolve(Reading(name, 90)) is null, $"Secondary temperature excluded: {name}");
Check(Resolve(Reading("GPU Core", 60), Reading("GPU Hot Spot", 90)) == 60, "Core wins over hotspot");
Check(Resolve(Reading("GPU Edge", 65)) == 65, "Edge remains supported");
var pair = new[] { Reading("GPU Core", 55), Reading("GPU Core", 75, "adapter/1") };
Check(Resolve(pair) == 75 && Resolve(pair.Reverse().ToArray()) == 75, "Same-name adapters retain independent cores");
ReadingChecks.Run(Check);
DailyUseChecks.Run(Check);
LanguageChecks.Run(Check);

var empty = new SystemSnapshot();
Check(empty.CpuUsage is null && empty.Timestamp is null, "Failed snapshot is not fresh zero");
Check(empty.NetworkDownBytesPerSecond is null, "Missing network is not zero");
Check((empty with { CpuUsage = 0 }).CpuUsage == 0, "Real zero CPU retained");
Check(MemoryOptimizer.CanTrimIdentity(10, 100, 100, 20, 30), "Matching background process eligible");
Check(!MemoryOptimizer.CanTrimIdentity(10, 100, 101, 20, 30), "Reused PID skipped");
Check(!MemoryOptimizer.CanTrimIdentity(10, 100, 100, 10, 30), "Current foreground skipped");
Check(!MemoryOptimizer.CanTrimIdentity(10, 100, 100, 20, 10), "Previous foreground skipped");

const string RyzenApu = "AMD Ryzen 9 5900HX with Radeon Graphics";
Check(!GpuTemperatureProvider.IsGpu("Cpu", RyzenApu), "A processor named after its graphics is not a GPU");
Check(GpuTemperatureProvider.IsGpu("GpuAmd", "AMD Radeon(TM) Graphics"), "Its integrated GPU is");
Check(GpuTemperatureProvider.IsGpu("GpuNvidia", "NVIDIA GeForce RTX 3070 Laptop GPU"), "Discrete GPU is");

const string Installed = @"C:\Program Files\PWE PC MONITOR\PwePcMonitor.exe";
const string Zip = @"C:\Users\me\Downloads\pwe\PwePcMonitor.exe";
string Entry(string path) => $"\"{path}\" --background";
Check(!StartupService.ShouldTakeOver(null, Installed, true, _ => true), "Launch at login off stays off");
Check(!StartupService.ShouldTakeOver(Entry(Installed), Installed, true, _ => true), "Own entry is left alone");
Check(StartupService.ShouldTakeOver(Entry(Zip), Installed, true, _ => true), "Installed copy takes over from a zip");
Check(!StartupService.ShouldTakeOver(Entry(Installed), Zip, false, _ => true), "A zip copy never takes over an installed one");
Check(StartupService.ShouldTakeOver(Entry(Installed), Zip, false, _ => false), "An entry whose program is gone is repaired");
Check(StartupService.IsUnder(Installed, @"C:\Program Files") && !StartupService.IsUnder(@"C:\Program Files (x86)\a.exe", @"C:\Program Files"), "Installed folder test is exact");

// Named events exist on Windows only; everything above also runs on a Mac or Linux.
if (!OperatingSystem.IsWindows())
{
    Console.WriteLine($"{checks} regression checks passed; the single-instance checks need Windows.");
    return;
}

var guard = $"PWE.PcMonitor.Test.{Guid.NewGuid():N}";
using var shown = new ManualResetEventSlim();
using var quit = new ManualResetEventSlim();
var first = AppInstance.Claim(guard);
Check(first is not null, "First copy starts");
Check(AppInstance.SignalShow(guard), "A signal sent before the first copy listens is kept");
first!.Listen(shown.Set, quit.Set);
Check(shown.Wait(5000) && !quit.IsSet, "Second launch shows the first copy");
Check(AppInstance.Claim(guard) is null, "Second copy does not start");
Check(AppInstance.SignalQuit(guard) && quit.Wait(5000), "Installer can ask the running copy to quit");
var release = Task.Run(async () => { await Task.Delay(400); first.Dispose(); });
using (var successor = AppInstance.Claim(guard, TimeSpan.FromSeconds(10)))
    Check(successor is not null, "An elevated restart waits for the old copy to leave");
await release;
Check(!AppInstance.SignalQuit(guard), "Nothing to signal once every copy has gone");
Console.WriteLine($"{checks} regression checks passed.");
