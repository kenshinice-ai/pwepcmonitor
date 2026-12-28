using System.Diagnostics;
using System.Runtime.InteropServices;
using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

/// <summary>One process at one moment. Times count in units of 100 ns.</summary>
internal readonly record struct ProcessSample(int Id, long Created, string Name, long Cpu, long WorkingSet);

/// <summary>Turns two looks at all processes into the busiest few.</summary>
internal sealed class ProcessTable
{
    private Dictionary<(int Id, long Created), long> _previous = [];
    private DateTimeOffset? _at;

    public IReadOnlyList<ProcessReading> Busiest(IReadOnlyList<ProcessSample> samples, DateTimeOffset now, int processors)
    {
        var elapsed = _at is { } at ? (now - at).Ticks : 0;
        // The number of a process is used again after it ends, so its start time is part of its identity.
        var readings = samples.Select(item => new ProcessReading(
            item.Name,
            elapsed > 0 && _previous.TryGetValue((item.Id, item.Created), out var before)
                ? Math.Max(0, item.Cpu - before) * 100d / elapsed / processors
                : 0,
            item.WorkingSet)).ToArray();
        _previous = samples.DistinctBy(item => (item.Id, item.Created)).ToDictionary(item => (item.Id, item.Created), item => item.Cpu);
        _at = now;
        return readings.OrderByDescending(item => item.CpuPercent).ThenByDescending(item => item.MemoryBytes).Take(6).ToArray();
    }
}

/// <summary>
/// Asks Windows once for all processes. Opening each one, as .NET does, fails for system services and
/// security software, and those were missing from the list just when they were the busy ones.
/// </summary>
internal sealed class ProcessReader
{
    private const int SystemProcessInformation = 5;
    private const int LengthMismatch = unchecked((int)0xC0000004);
    // Pinned, because Windows writes addresses of names inside it.
    private byte[] _buffer = GC.AllocateUninitializedArray<byte>(1 << 20, pinned: true);

    public IReadOnlyList<ProcessSample> Read()
    {
        // The layout below is the 64-bit one. A 32-bit build would read nonsense.
        if (IntPtr.Size == 8)
            for (var tries = 0; tries < 4; tries++)
            {
                var status = NtQuerySystemInformation(SystemProcessInformation, _buffer, _buffer.Length, out var needed);
                if (status == 0) return Parse(_buffer);
                if (status != LengthMismatch) break;
                // Processes start while we ask, so leave some room.
                _buffer = GC.AllocateUninitializedArray<byte>(Math.Max(needed, _buffer.Length) + (256 << 10), pinned: true);
            }
        return ReadOneByOne();
    }

    /// <summary>A chain of SYSTEM_PROCESS_INFORMATION records. The names lie in the same buffer.</summary>
    private static List<ProcessSample> Parse(byte[] buffer)
    {
        var result = new List<ProcessSample>(256);
        var start = Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0);
        for (var offset = 0; ;)
        {
            var record = buffer.AsSpan(offset);
            var id = (int)MemoryMarshal.Read<long>(record[80..]);
            if (id != 0) // The idle process stands for unused time.
                result.Add(new ProcessSample(
                    id,
                    MemoryMarshal.Read<long>(record[32..]),
                    NameOf(buffer, MemoryMarshal.Read<nint>(record[64..]) - start, MemoryMarshal.Read<ushort>(record[56..])),
                    MemoryMarshal.Read<long>(record[40..]) + MemoryMarshal.Read<long>(record[48..]),
                    MemoryMarshal.Read<long>(record[144..])));
            var next = MemoryMarshal.Read<int>(record);
            if (next == 0) return result;
            offset += next;
        }
    }

    private static string NameOf(byte[] buffer, nint at, int length)
    {
        if (length == 0 || at < 0 || at + length > buffer.Length) return "System";
        var name = MemoryMarshal.Cast<byte, char>(buffer.AsSpan((int)at, length)).ToString();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    internal static List<ProcessSample> ReadOneByOne()
    {
        var result = new List<ProcessSample>();
        foreach (var process in Process.GetProcesses())
            using (process)
                try
                {
                    result.Add(new ProcessSample(process.Id, process.StartTime.ToFileTimeUtc(), process.ProcessName, process.TotalProcessorTime.Ticks, process.WorkingSet64));
                }
                catch
                {
                    // Protected and exiting processes are expected to be unreadable.
                }
        return result;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int kind, [Out] byte[] buffer, int length, out int needed);
}
