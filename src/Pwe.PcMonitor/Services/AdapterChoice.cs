namespace Pwe.PcMonitor.Services;

internal static class AdapterChoice
{
    /// <summary>
    /// The adapter that leads to the internet: one with a gateway comes first. The current one stays as
    /// long as no better one turns up, so two equal adapters do not take turns.
    /// </summary>
    public static string? Pick(IEnumerable<(string Id, bool HasGateway)> adapters, string? current) => adapters
        .OrderByDescending(item => item.HasGateway)
        .ThenByDescending(item => item.Id == current)
        .ThenBy(item => item.Id, StringComparer.Ordinal)
        .Select(item => item.Id)
        .FirstOrDefault();
}
