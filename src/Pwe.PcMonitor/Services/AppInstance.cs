using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Pwe.PcMonitor.Services;

/// <summary>
/// One monitor per Windows session. The first copy owns two named events: a second launch sets
/// "Show" and leaves, and the installer sets "Quit" before it replaces or removes files
/// (installer/PwePcMonitor.iss uses the same names).
/// </summary>
/// <remarks>
/// The copy that is running may be elevated ("Restart with sensor access") while the next launch is
/// not, so the events carry their own descriptor: people signed in to this session may signal them,
/// at medium integrity. Both signals only do what the tray menu already offers.
/// </remarks>
internal sealed class AppInstance : IDisposable
{
    public const string DefaultName = "PWE.PcMonitor";

    private const uint SignalAndWait = 0x00100002; // SYNCHRONIZE | EVENT_MODIFY_STATE
    private const uint ModifyState = 0x0002;
    private const int ErrorAccessDenied = 5;
    private const int ErrorAlreadyExists = 183;
    private const string Descriptor =
        "D:(A;;0x100002;;;IU)(A;;0x1f0003;;;BA)(A;;0x1f0003;;;SY)S:(ML;;NW;;;ME)";

    private readonly AutoResetEvent? _show;
    private readonly AutoResetEvent? _quit;
    private readonly List<RegisteredWaitHandle> _waits = [];

    private AppInstance(AutoResetEvent? show, AutoResetEvent? quit)
    {
        _show = show;
        _quit = quit;
    }

    /// <summary>
    /// Returns null when another copy already runs in this session. <paramref name="wait"/> gives a
    /// copy that is on its way out (an elevated restart) time to finish.
    /// </summary>
    public static AppInstance? Claim(string name, TimeSpan wait = default)
    {
        var deadline = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        while (true)
        {
            var show = Create(ShowName(name), out var error);
            if (show is not null && error != ErrorAlreadyExists)
                return new AppInstance(show, Create(QuitName(name), out _));

            show?.Dispose();
            if (show is null && error != ErrorAccessDenied)
            {
                // Never let the guard itself stop the monitor from starting.
                AppDiagnostics.Write("Single-instance guard unavailable", new Win32Exception(error));
                return new AppInstance(null, null);
            }
            if (Environment.TickCount64 >= deadline) return null;
            Thread.Sleep(150);
        }
    }

    public static bool SignalShow(string name)
    {
        // The person just launched this process, so it may pass the foreground on.
        AllowSetForegroundWindow(-1);
        return Signal(ShowName(name));
    }

    public static bool SignalQuit(string name) => Signal(QuitName(name));

    /// <summary>The callbacks run on a pool thread; the caller moves them to its dispatcher.</summary>
    public void Listen(Action show, Action quit)
    {
        Register(_show, show);
        Register(_quit, quit);
    }

    /// <summary>
    /// Ignores the signals from here on, and still counts as the running copy until the process ends:
    /// the next copy must not open the hardware while this one is closing it.
    /// </summary>
    public void StopListening()
    {
        foreach (var wait in _waits) wait.Unregister(null);
        _waits.Clear();
    }

    public void Dispose()
    {
        StopListening();
        _show?.Dispose();
        _quit?.Dispose();
    }

    private void Register(AutoResetEvent? signal, Action action)
    {
        if (signal is null) return;
        _waits.Add(ThreadPool.RegisterWaitForSingleObject(
            signal, (_, _) => action(), null, Timeout.Infinite, executeOnlyOnce: false));
    }

    private static string ShowName(string name) => $@"Local\{name}.Show";
    private static string QuitName(string name) => $@"Local\{name}.Quit";

    private static AutoResetEvent? Create(string name, out int error)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor(Descriptor, 1, out var descriptor, IntPtr.Zero))
        {
            error = Marshal.GetLastPInvokeError();
            return null;
        }
        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                Descriptor = descriptor
            };
            var handle = CreateEventEx(ref attributes, name, 0, SignalAndWait);
            error = Marshal.GetLastPInvokeError();
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            var result = new AutoResetEvent(false);
            result.SafeWaitHandle.Dispose();
            result.SafeWaitHandle = handle;
            return result;
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    private static bool Signal(string name)
    {
        using var handle = OpenEvent(ModifyState, false, name);
        return !handle.IsInvalid && SetEvent(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr Descriptor;
        public int InheritHandle;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string text, uint revision, out IntPtr descriptor, IntPtr size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateEventExW")]
    private static extern SafeWaitHandle CreateEventEx(ref SecurityAttributes attributes, string name, uint flags, uint access);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "OpenEventW")]
    private static extern SafeWaitHandle OpenEvent(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetEvent(SafeWaitHandle handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
