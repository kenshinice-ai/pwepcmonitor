using Pwe.PcMonitor.Models;

namespace Pwe.PcMonitor.Services;

/// <summary>
/// Leaves out the board's empty fan connectors. Zero alone does not mean empty: a graphics card stops
/// its fans when it is cool, and so may a case fan. So only a board connector counts, and only until
/// the first time it turns.
/// </summary>
internal sealed class FanHeaders
{
    private readonly HashSet<string> _turned = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<FanReading> InUse(IReadOnlyList<FanReading> fans)
    {
        foreach (var fan in fans)
            if (fan.Rpm is > 0) _turned.Add(fan.Id);
        return fans.Where(fan => !fan.OnBoard || fan.Rpm is not 0 || _turned.Contains(fan.Id)).ToArray();
    }
}
