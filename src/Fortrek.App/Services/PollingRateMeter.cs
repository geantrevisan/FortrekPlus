using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Fortrek.App.Infrastructure;
using HidSharp;

namespace Fortrek.App.Services;

/// <summary>
/// Measures the real report rate of the Fortrek, counting only reports from its receiver/cable (VID 3554).
/// Windows: Raw Input (WM_INPUT), one message per HID report. Linux/macOS: the mouse collection is read directly
/// through hidraw / IOKit (needs the udev rule on Linux and the Input Monitoring permission on macOS).
/// </summary>
public sealed class PollingRateMeter : ObservableObject, IDisposable
{
    private static readonly int[] FortrekPids = [0xF5D5, 0xF511];

    private readonly object _lock = new();
    private readonly Queue<long> _stamps = new();
    private readonly DispatcherTimer _ui = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private long _total;
    private long _lastMove;

    private TopLevel? _window;
    private Win32Properties.CustomWndProcHookCallback? _hook;
    private readonly Dictionary<IntPtr, bool> _isFortrek = [];

    private CancellationTokenSource? _readCts;
    private readonly List<HidStream> _streams = [];

    public PollingRateMeter()
    {
        _ui.Tick += (_, _) => Refresh();
    }

    private bool _running;
    public bool IsRunning { get => _running; private set => Set(ref _running, value); }

    private int _current;
    public int CurrentHz { get => _current; private set => Set(ref _current, value); }

    private int _peak;
    public int PeakHz { get => _peak; private set => Set(ref _peak, value); }

    private string _hint = "Clique em Iniciar e mova o mouse rápido, em círculos.";
    public string Hint { get => _hint; private set => Set(ref _hint, value); }

    public void Start(TopLevel? window)
    {
        if (IsRunning) return;
        var ok = OperatingSystem.IsWindows() ? StartRawInput(window) : StartHid();
        if (!ok) return;
        lock (_lock) _stamps.Clear();
        PeakHz = 0;
        CurrentHz = 0;
        _total = 0;
        IsRunning = true;
        Hint = "Mova o mouse rápido, em círculos, por alguns segundos…";
        _ui.Start();
    }

    public void Stop()
    {
        if (!IsRunning) return;
        if (OperatingSystem.IsWindows()) StopRawInput();
        else StopHid();
        _ui.Stop();
        IsRunning = false;
        CurrentHz = 0;
        Hint = PeakHz > 0 ? $"Taxa máxima medida: {PeakHz:N0} Hz." : "Nenhum movimento do Fortrek detectado.";
    }

    private void Count()
    {
        var now = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            _stamps.Enqueue(now);
            _lastMove = now;
            _total++;
        }
    }

    private void Refresh()
    {
        var now = Stopwatch.GetTimestamp();
        var window = Stopwatch.Frequency; // 1 s
        int count;
        long first, total, last;
        lock (_lock)
        {
            while (_stamps.Count > 0 && now - _stamps.Peek() > window) _stamps.Dequeue();
            count = _stamps.Count;
            first = count > 0 ? _stamps.Peek() : now;
            total = _total;
            last = _lastMove;
        }
        var moving = total > 0 && now - last < Stopwatch.Frequency / 5;
        CurrentHz = moving ? count : 0;
        // only trust full windows of continuous movement for the peak
        if (moving && count > 0 && now - first > window * 9 / 10)
            PeakHz = Math.Max(PeakHz, count);
        if (total == 0) Hint = "Mova o Fortrek… (outros mouses são ignorados)";
        else if (!moving) Hint = "Continue movendo para medir.";
        else Hint = "Medindo…";
    }

    public void Dispose() => Stop();

    // ---------------- Linux / macOS: read the mouse collection ----------------

    private bool StartHid()
    {
        var mice = new List<(HidSharp.HidDevice Device, HashSet<byte> Ids)>();
        try
        {
            foreach (var d in DeviceList.Local.GetHidDevices(0x3554).Where(d => FortrekPids.Contains(d.ProductID)))
            {
                try
                {
                    var ids = d.GetReportDescriptor().DeviceItems
                        .Where(i => i.Usages.GetAllValues().Contains(0x00010002u)) // Generic Desktop / Mouse
                        .SelectMany(i => i.InputReports.Select(r => r.ReportID))
                        .ToHashSet();
                    if (ids.Count > 0) mice.Add((d, ids));
                }
                catch (Exception)
                {
                    // descriptor unreadable: not ours to measure
                }
            }
        }
        catch (Exception)
        {
            // HID enumeration unavailable
        }
        if (mice.Count == 0)
        {
            Hint = "Receptor do Fortrek não encontrado.";
            return false;
        }

        _readCts = new CancellationTokenSource();
        foreach (var (device, ids) in mice)
        {
            if (!device.TryOpen(out var stream)) continue;
            _streams.Add(stream);
            var ct = _readCts.Token;
            new Thread(() => ReadLoop(stream, ids, ct)) { IsBackground = true, Name = "PollingRateMeter" }.Start();
        }
        if (_streams.Count == 0)
        {
            Hint = OperatingSystem.IsMacOS()
                ? "Sem acesso ao mouse: permita o Fortrek Plus em Ajustes do Sistema › Privacidade e Segurança › Monitoramento de Entrada."
                : "Sem permissão para ler o mouse: instale a regra udev (scripts/install-linux.sh) e reconecte o receptor.";
            _readCts = null;
            return false;
        }
        return true;
    }

    private void ReadLoop(HidStream stream, HashSet<byte> ids, CancellationToken ct)
    {
        var buffer = new byte[Math.Max(64, SafeLength(stream))];
        stream.ReadTimeout = 300;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var n = stream.Read(buffer, 0, buffer.Length);
                if (n > 0 && ids.Contains(buffer[0]) && HasMotion(buffer, n)) Count();
            }
            catch (TimeoutException)
            {
                // idle
            }
            catch (Exception)
            {
                break; // closed or unplugged
            }
        }
    }

    private static int SafeLength(HidStream s)
    {
        try { return s.Device.GetMaxInputReportLength(); } catch { return 64; }
    }

    /// <summary>Any non-zero byte after the report ID and the buttons byte means X/Y/wheel movement.</summary>
    private static bool HasMotion(byte[] b, int n)
    {
        for (var i = 2; i < n; i++) if (b[i] != 0) return true;
        return false;
    }

    private void StopHid()
    {
        _readCts?.Cancel();
        _readCts = null;
        foreach (var s in _streams) { try { s.Dispose(); } catch { /* ignore */ } }
        _streams.Clear();
    }

    // ---------------- Windows: Raw Input ----------------

    private const int WM_INPUT = 0x00FF;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const uint RIDEV_REMOVE = 0x00000001;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIM_TYPEMOUSE = 0;
    private const uint RIDI_DEVICENAME = 0x20000007;
    private static readonly string[] FortrekIds = ["VID_3554&PID_F5D5", "VID_3554&PID_F511"];

    private bool StartRawInput(TopLevel? window)
    {
        if (window?.TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == IntPtr.Zero) return false;
        _window = window;
        _hook = Hook;
        Win32Properties.AddWndProcHookCallback(window, _hook);
        var rid = new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = hwnd };
        if (!RegisterRawInputDevices([rid], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            StopRawInput();
            Hint = "Não foi possível registrar a entrada do mouse.";
            return false;
        }
        return true;
    }

    private void StopRawInput()
    {
        var rid = new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_REMOVE, hwndTarget = IntPtr.Zero };
        RegisterRawInputDevices([rid], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        if (_window is not null && _hook is not null) Win32Properties.RemoveWndProcHookCallback(_window, _hook);
        _window = null;
        _hook = null;
    }

    private IntPtr Hook(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_INPUT) return IntPtr.Zero;
        uint size = 0;
        var headerSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
        GetRawInputData(lParam, RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0) return IntPtr.Zero;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(lParam, RID_INPUT, buf, ref size, headerSize) != size) return IntPtr.Zero;
            var header = Marshal.PtrToStructure<RAWINPUTHEADER>(buf);
            if (header.dwType != RIM_TYPEMOUSE || !IsFortrek(header.hDevice)) return IntPtr.Zero;
            // lLastX / lLastY follow the RAWINPUTHEADER and the 4-byte flags/buttons fields
            var dx = Marshal.ReadInt32(buf, (int)headerSize + 12);
            var dy = Marshal.ReadInt32(buf, (int)headerSize + 16);
            if (dx == 0 && dy == 0) return IntPtr.Zero;
            Count();
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
        return IntPtr.Zero;
    }

    private bool IsFortrek(IntPtr device)
    {
        if (_isFortrek.TryGetValue(device, out var known)) return known;
        uint chars = 0;
        GetRawInputDeviceInfo(device, RIDI_DEVICENAME, IntPtr.Zero, ref chars);
        var result = false;
        if (chars > 0)
        {
            var buf = Marshal.AllocHGlobal((int)chars * 2);
            try
            {
                if (GetRawInputDeviceInfo(device, RIDI_DEVICENAME, buf, ref chars) > 0)
                {
                    var name = Marshal.PtrToStringUni(buf) ?? "";
                    result = FortrekIds.Any(id => name.Contains(id, StringComparison.OrdinalIgnoreCase));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        _isFortrek[device] = result;
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data, ref uint size, uint headerSize);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, IntPtr data, ref uint size);
}
