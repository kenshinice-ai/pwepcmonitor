using Microsoft.Win32;

namespace Pwe.PcMonitor.Services;

public enum StartupState
{
    Off,
    On,
    /// <summary>The entry is there, and the person switched it off in Task Manager or Windows Settings.</summary>
    OffInWindows
}

public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "PWE PC MONITOR";

    public static bool IsEnabled => State == StartupState.On;

    public static StartupState State
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: false);
                return StateOf(key?.GetValue(ValueName) as string, approved?.GetValue(ValueName) as byte[]);
            }
            catch
            {
                return StartupState.Off;
            }
        }
    }

    /// <summary>
    /// Task Manager leaves the entry in place and notes its own switch elsewhere: an odd first byte
    /// means off. Without a note, the entry counts.
    /// </summary>
    internal static StartupState StateOf(string? entry, byte[]? approval) =>
        string.IsNullOrWhiteSpace(entry) ? StartupState.Off
        : approval is { Length: > 0 } && (approval[0] & 1) == 1 ? StartupState.OffInWindows
        : StartupState.On;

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
        catch (Exception exception)
        {
            AppDiagnostics.Write("Launch at login could not be changed", exception);
            return false;
        }
    }
}
