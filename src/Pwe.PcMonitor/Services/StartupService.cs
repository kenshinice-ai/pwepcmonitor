using Microsoft.Win32;

namespace Pwe.PcMonitor.Services;

public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "PWE PC MONITOR";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
                return key?.GetValue(ValueName) is string;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// The entry stores a full path. Points it here when the copy it names is gone, or when this is
    /// the installed copy taking over from an extracted zip. A zip copy never takes it from an
    /// installed one.
    /// </summary>
    public static void RepairEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            var installed = IsUnder(Environment.ProcessPath, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            if (!ShouldTakeOver(key?.GetValue(ValueName) as string, Environment.ProcessPath, installed, File.Exists)) return;
            AppDiagnostics.Write($"Launch at login now starts this copy: {SetEnabled(true)}");
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Launch-at-login entry could not be checked", exception);
        }
    }

    internal static bool ShouldTakeOver(string? entry, string? current, bool currentIsInstalled, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(entry) || string.IsNullOrWhiteSpace(current)) return false;
        var parts = entry.Split('"');
        var target = parts.Length >= 3 ? parts[1] : entry.Trim();
        if (target.Equals(current, StringComparison.OrdinalIgnoreCase)) return false;
        return currentIsInstalled || !exists(target);
    }

    internal static bool IsUnder(string? path, string folder) =>
        !string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(folder) &&
        path.StartsWith(folder.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled)
            {
                var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Executable path unavailable.");
                key.SetValue(ValueName, $"\"{executable}\" --background");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
