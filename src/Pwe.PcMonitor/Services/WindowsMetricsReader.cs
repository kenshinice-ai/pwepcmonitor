using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

internal sealed class WindowsMetricsReader
{
    private readonly CpuCounterBaseline _cpuBaseline = new();
    private readonly NetworkCounterBaseline _networkBaseline = new();
    private string? _networkId;
    private readonly Dictionary<int, (TimeSpan Cpu, DateTimeOffset At)> _processBaselines = [];

    public BasicMetrics Read()
    {
        var now = DateTimeOffset.UtcNow;
        var (networkName, ip, down, up) = ReadNetwork(now);
        var (total, available) = ReadMemory();
        var (diskName, diskTotal, diskFree) = ReadDisk();
        var battery = ReadBattery();

        return new BasicMetrics(
            ReadCpuUsage(),
            ReadProcessorName(),
            total,
            available,
            diskName,
            diskTotal,
            diskFree,
            networkName,
            ip,
            down,
            up,
            TimeSpan.FromMilliseconds(GetTickCount64()),
            battery,
            ReadProcesses(now));
    }

    private double? ReadCpuUsage()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            _cpuBaseline.Reset();
            return null;
        }
        return _cpuBaseline.Read(ToUInt64(idle), ToUInt64(kernel), ToUInt64(user));
    }

    private static string ReadProcessorName()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "Windows PC";
        }
        catch
        {
            return "Windows PC";
        }
    }

    private static (ulong Total, ulong Available) ReadMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status)
            ? (status.TotalPhysical, status.AvailablePhysical)
            : (0, 0);
    }

    private static (string Name, long Total, long Free) ReadDisk()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(root);
            return ($"{drive.Name.TrimEnd('\\')} · {drive.VolumeLabel}".TrimEnd(' ', '·'), drive.TotalSize, drive.AvailableFreeSpace);
        }
        catch
        {
            return ("System drive", 0, 0);
        }
    }

    private (string Name, string Ip, double? Down, double? Up) ReadNetwork(DateTimeOffset now)
    {
        try
        {
            var adapters = NetworkInterface.GetAllNetworkInterfaces()
                .Where(item => item.OperationalStatus == OperationalStatus.Up &&
                               item.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
                .Select(item => (Interface: item, Properties: item.GetIPProperties()))
                .ToArray();
            var chosen = AdapterChoice.Pick(
                adapters.Select(item => (item.Interface.Id, item.Properties.GatewayAddresses.Any(gateway => !IPAddress.Any.Equals(gateway.Address)))),
                _networkId);
            var active = adapters.FirstOrDefault(item => item.Interface.Id == chosen);

            if (active.Interface is null)
            {
                _networkId = null;
                _networkBaseline.Reset();
                return ("Network", "—", null, null);
            }
            _networkId = active.Interface.Id;
            var stats = active.Interface.GetIPStatistics();
            var ip = active.Properties.UnicastAddresses
                .FirstOrDefault(address => address.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
            var (down, up) = _networkBaseline.Read(_networkId, stats.BytesReceived, stats.BytesSent, now);
            return (active.Interface.Name, ip ?? "—", down, up);
        }
        catch
        {
            _networkId = null;
            _networkBaseline.Reset();
            return ("Network", "—", null, null);
        }
    }

    private static BatteryStatus ReadBattery() => GetSystemPowerStatus(out var status)
        ? BatteryStatus.Read(status.AcLine, status.BatteryFlag, status.BatteryLifePercent)
        : default;

    private IReadOnlyList<ProcessReading> ReadProcesses(DateTimeOffset now)
    {
        var readings = new List<ProcessReading>();
        var seen = new HashSet<int>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    seen.Add(process.Id);
                    var cpu = process.TotalProcessorTime;
                    var usage = 0d;
                    if (_processBaselines.TryGetValue(process.Id, out var previous))
                    {
                        var elapsed = (now - previous.At).TotalSeconds;
                        if (elapsed > 0)
                        {
                            usage = Math.Max(0, (cpu - previous.Cpu).TotalSeconds / elapsed * 100 / Environment.ProcessorCount);
                        }
                    }
                    _processBaselines[process.Id] = (cpu, now);
                    readings.Add(new ProcessReading(process.ProcessName, usage, process.WorkingSet64));
                }
                catch
                {
                    // Protected and exiting processes are expected to be unreadable.
                }
            }
        }

        foreach (var stale in _processBaselines.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            _processBaselines.Remove(stale);
        }
        return readings.OrderByDescending(item => item.CpuPercent).ThenByDescending(item => item.MemoryBytes).Take(6).ToArray();
    }

    private static ulong ToUInt64(System.Runtime.InteropServices.ComTypes.FILETIME value) =>
        ((ulong)(uint)value.dwHighDateTime << 32) | (uint)value.dwLowDateTime;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(
        out System.Runtime.InteropServices.ComTypes.FILETIME idle,
        out System.Runtime.InteropServices.ComTypes.FILETIME kernel,
        out System.Runtime.InteropServices.ComTypes.FILETIME user);

    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLine;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}

internal sealed record BasicMetrics(
    double? CpuUsage,
    string ProcessorName,
    ulong MemoryTotal,
    ulong MemoryAvailable,
    string DiskName,
    long DiskTotal,
    long DiskFree,
    string NetworkName,
    string IpAddress,
    double? NetworkDown,
    double? NetworkUp,
    TimeSpan Uptime,
    BatteryStatus Battery,
    IReadOnlyList<ProcessReading> Processes);
