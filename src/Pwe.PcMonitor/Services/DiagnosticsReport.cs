using System.Globalization;
using System.Text;
using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

/// <summary>
/// The text behind "Copy diagnostics". People paste it into a public issue, so it holds the hardware
/// and its channels, and nothing about the person: no PC or user name, address, drive label, adapter
/// name, process or serial number.
/// </summary>
internal static class DiagnosticsReport
{
    public static string Build(SystemSnapshot snapshot, IEnumerable<string> notes, string version, string windows,
        bool elevated, bool pawnIo, string ownCost, string machineName, string userName)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"PWE PC MONITOR {version} · {windows}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Administrator: {(elevated ? "yes" : "no")} · PawnIO: {(pawnIo ? "installed" : "not installed")}");
        text.AppendLine(CultureInfo.InvariantCulture, $"{snapshot.ProcessorName} · {Environment.ProcessorCount} threads · {snapshot.MemoryTotal / 1073741824d:0.0} GB");
        text.AppendLine(CultureInfo.InvariantCulture, $"Own cost: {ownCost}");
        text.AppendLine().AppendLine("Notes");
        foreach (var note in notes) text.AppendLine(CultureInfo.InvariantCulture, $"- {note}");
        text.AppendLine().AppendLine("Channels");
        // An adapter carries the name the person gave it, such as a VPN's.
        foreach (var sensor in snapshot.Sensors.Where(sensor => !sensor.DeviceType.Equals("Network", StringComparison.OrdinalIgnoreCase)))
            text.AppendLine(CultureInfo.InvariantCulture, $"{sensor.DeviceType} | {sensor.Group} | {sensor.Type} | {sensor.Name} | {sensor.Value:0.###} {sensor.Unit}");

        var result = text.ToString();
        foreach (var name in new[] { machineName, userName })
            if (name.Length >= 3) result = result.Replace(name, "…", StringComparison.OrdinalIgnoreCase);
        return result;
    }
}
