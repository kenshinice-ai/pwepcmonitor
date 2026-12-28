using System.Diagnostics;
using System.Globalization;

namespace Pwe.PcMonitor.Services;

/// <summary>
/// What the monitor itself costs: the time a sample takes, its share of the processor and its memory.
/// It writes one line to the log every ten minutes, and Copy diagnostics shows the last one.
/// </summary>
internal sealed class SelfMeter
{
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(10);
    private (DateTimeOffset At, TimeSpan Cpu)? _start;
    private int _samples;
    private double _total;
    private double _longest;

    public string Summary { get; private set; } = string.Empty;

    public void Record(double milliseconds)
    {
        using var process = Process.GetCurrentProcess();
        var line = Record(milliseconds, DateTimeOffset.UtcNow, process.TotalProcessorTime, process.WorkingSet64, Environment.ProcessorCount);
        if (line is not null) AppDiagnostics.Write($"Own cost: {line}");
    }

    /// <summary>Returns the line when a period ends. The period before it starts from nothing.</summary>
    internal string? Record(double milliseconds, DateTimeOffset now, TimeSpan cpu, long workingSet, int processors)
    {
        _start ??= (now, cpu);
        _samples++;
        _total += milliseconds;
        _longest = Math.Max(_longest, milliseconds);
        var elapsed = now - _start.Value.At;
        if (elapsed <= TimeSpan.Zero) return null;

        var share = (cpu - _start.Value.Cpu) / elapsed / processors;
        Summary = string.Create(CultureInfo.InvariantCulture,
            $"sample {_total / _samples:0} ms on average, {_longest:0} ms at most · {share:0.00%} of the processor · {workingSet / 1048576d:0} MB · over {elapsed.TotalMinutes:0.0} min");
        if (elapsed < Period) return null;
        (_start, _samples, _total, _longest) = ((now, cpu), 0, 0, 0);
        return Summary;
    }
}
