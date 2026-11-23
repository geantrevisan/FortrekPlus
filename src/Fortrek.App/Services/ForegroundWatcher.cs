using System.Diagnostics;
using System.Windows.Threading;
using Fortrek.App.Infrastructure;

namespace Fortrek.App.Services;

/// <summary>Raises <see cref="ProcessChanged"/> with the executable name (e.g. "cs2.exe") of the foreground window.</summary>
public sealed class ForegroundWatcher : IDisposable
{
    private readonly NativeMethods.WinEventDelegate _proc; // keep delegate alive
    private readonly DispatcherTimer _debounce;
    private IntPtr _hook;
    private string? _last;

    public event EventHandler<string>? ProcessChanged;

    public ForegroundWatcher()
    {
        _proc = (_, _, _, _, _, _, _) => { _debounce!.Stop(); _debounce.Start(); };
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Check(); };
    }

    public void Start()
    {
        if (_hook != IntPtr.Zero) return;
        _hook = NativeMethods.SetWinEventHook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _proc, 0, 0, NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
        Check();
    }

    public static string? CurrentProcessName()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName + ".exe";
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Check()
    {
        var name = CurrentProcessName();
        if (name is null || string.Equals(name, _last, StringComparison.OrdinalIgnoreCase)) return;
        _last = name;
        ProcessChanged?.Invoke(this, name);
    }

    public void Dispose()
    {
        _debounce.Stop();
        if (_hook != IntPtr.Zero) NativeMethods.UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
    }
}
