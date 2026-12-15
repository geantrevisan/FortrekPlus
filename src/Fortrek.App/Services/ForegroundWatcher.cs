using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Fortrek.App.Services;

/// <summary>
/// Raises <see cref="ProcessChanged"/> with the name of the program in the foreground. Windows is event-driven
/// (SetWinEventHook); Linux (X11/XWayland) and macOS are polled.
/// </summary>
public sealed class ForegroundWatcher : IDisposable
{
    private readonly WinEventDelegate? _proc; // keep the delegate alive while hooked
    private readonly DispatcherTimer _timer;
    private IntPtr _hook;
    private string? _last;

    public event EventHandler<string>? ProcessChanged;

    public ForegroundWatcher()
    {
        if (OperatingSystem.IsWindows())
        {
            // debounce: fires once the foreground settles
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => { _timer.Stop(); Check(); };
            _proc = (_, _, _, _, _, _, _) => { _timer.Stop(); _timer.Start(); };
        }
        else
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _timer.Tick += (_, _) => Check();
        }
    }

    public void Start()
    {
        if (OperatingSystem.IsWindows())
        {
            if (_hook != IntPtr.Zero) return;
            const uint EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0x0000, WINEVENT_SKIPOWNPROCESS = 0x0002;
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc!, 0, 0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        }
        else if (PlatformApps.CanDetectForeground)
        {
            _timer.Start();
        }
        Check();
    }

    private void Check()
    {
        var name = PlatformApps.ForegroundProcessName();
        if (name is null || string.Equals(name, _last, StringComparison.OrdinalIgnoreCase)) return;
        _last = name;
        ProcessChanged?.Invoke(this, name);
    }

    public void Dispose()
    {
        _timer.Stop();
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
    }

    private delegate void WinEventDelegate(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmod, WinEventDelegate proc, uint idProcess, uint idThread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
}
