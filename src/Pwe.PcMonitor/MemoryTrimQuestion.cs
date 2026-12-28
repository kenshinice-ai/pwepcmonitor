using System.Windows;
using Pwe.PcMonitor.Services;

namespace Pwe.PcMonitor;

/// <summary>The question before "Optimize memory". Every way to start it asks the same thing.</summary>
internal static class MemoryTrimQuestion
{
    public static bool Ask(Window owner) => MessageBox.Show(
        owner,
        Localizer.T("Do not run this while a background app is doing time-sensitive work. That app may slow down while Windows pages its memory back in. PWE trims large working sets of other apps in this session. It skips the current and previous foreground apps and closes nothing. The reported reduction is an estimate, not guaranteed free memory.") + "\n\n" + Localizer.T("Continue?"),
        Localizer.T("Optimize memory"),
        MessageBoxButton.YesNo,
        MessageBoxImage.Warning,
        MessageBoxResult.No) == MessageBoxResult.Yes;
}
