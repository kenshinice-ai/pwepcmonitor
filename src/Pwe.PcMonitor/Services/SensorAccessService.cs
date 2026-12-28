using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

namespace Pwe.PcMonitor.Services;

public enum ElevatedRestart { Started, Cancelled, Failed }

/// <summary>
/// Keeps privileged sensor setup behind explicit user actions. The monitor itself
/// remains asInvoker and never silently installs a kernel driver.
/// </summary>
public static class SensorAccessService
{
    public const string GuideUrl = "https://github.com/namazso/PawnIO.Setup/releases";
    public const string InstallerUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe";

    private const int CancelledByPerson = 1223; // ERROR_CANCELLED

    /// <summary>Tells the elevated copy to wait for this one to leave (AppInstance).</summary>
    public const string AfterRestartArgument = "--after-restart";

    public static bool IsPawnIoInstalled
    {
        get
        {
            try
            {
                // The library looks this up once and remembers it for the whole run, so a driver
                // installed meanwhile would never be found. Same key and value as the library.
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                using var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                return Version.TryParse(key?.GetValue("DisplayVersion") as string, out _);
            }
            catch (Exception exception)
            {
                AppDiagnostics.Write("PawnIO availability check failed", exception);
                return false;
            }
        }
    }

    public static bool IsElevated
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }
    }

    public static ElevatedRestart TryRestartElevated()
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable)) return ElevatedRestart.Failed;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                Arguments = AfterRestartArgument,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas"
            });
            return ElevatedRestart.Started;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == CancelledByPerson)
        {
            return ElevatedRestart.Cancelled;
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write("Elevated sensor restart failed", exception);
            return ElevatedRestart.Failed;
        }
    }

    public static bool OpenGuide()
    {
        return OpenUrl(GuideUrl, "Sensor support guide");
    }

    /// <summary>
    /// Opens the official PawnIO installer download in the user's browser. The
    /// app deliberately does not download or execute a kernel installer itself:
    /// the user can review the official release and approve the UAC prompt in
    /// the normal Windows shell.
    /// </summary>
    public static bool OpenInstaller()
    {
        return OpenUrl(InstallerUrl, "PawnIO installer");
    }

    private static bool OpenUrl(string url, string description)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch (Exception exception)
        {
            AppDiagnostics.Write($"{description} could not be opened", exception);
            return false;
        }
    }
}
