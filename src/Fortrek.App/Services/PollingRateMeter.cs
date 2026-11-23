using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Fortrek.App.Infrastructure;

namespace Fortrek.App.Services;

/// <summary>
/// Measures the real report rate of the Fortrek with Raw Input (WM_INPUT), counting only reports from
/// devices whose path contains VID_3554 and one of the Fortrek PIDs. Each WM_INPUT is one HID report.
/// </summary>
public sealed class PollingRateMeter : ObservableObject, IDisposable
{
    private const int WM_INPUT = 0x00FF;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const uint RIDEV_REMOVE = 0x00000001;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIM_TYPEMOUSE = 0;
    private const uint RIDI_DEVICENAME = 0x20000007;

    private static readonly string[] FortrekIds = ["VID_3554&PID_F5D5", "VID_3554&PID_F511"];

    private readonly Dictionary<IntPtr, bool> _isFortrek = [];
    private readonly Queue<long> _stamps = new();
    private readonly DispatcherTimer _ui = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private HwndSource? _source;
    private long _total;
    private long _lastMove;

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

    public void Start(IntPtr hwnd)
    {
        if (IsRunning || hwnd == IntPtr.Zero) return;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(Hook);
        var rid = new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = hwnd };
        if (!RegisterRawInputDevices([rid], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            Hint = "Não foi possível registrar a entrada do mouse.";
            return;
        }
        _stamps.Clear();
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
        var rid = new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_REMOVE, hwndTarget = IntPtr.Zero };
        RegisterRawInputDevices([rid], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        _source?.RemoveHook(Hook);
        _source = null;
        _ui.Stop();
        IsRunning = false;
        CurrentHz = 0;
        Hint = PeakHz > 0 ? $"Taxa máxima medida: {PeakHz:N0} Hz." : "Nenhum movimento do Fortrek detectado.";
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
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
            var now = Stopwatch.GetTimestamp();
            _stamps.Enqueue(now);
            _lastMove = now;
            _total++;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
        return IntPtr.Zero;
    }

    private void Refresh()
    {
        var now = Stopwatch.GetTimestamp();
        var window = Stopwatch.Frequency; // 1 s
        while (_stamps.Count > 0 && now - _stamps.Peek() > window) _stamps.Dequeue();
        var moving = _total > 0 && now - _lastMove < Stopwatch.Frequency / 5;
        CurrentHz = moving ? _stamps.Count : 0;
        // only trust full windows of continuous movement for the peak
        if (moving && _stamps.Count > 0 && now - _stamps.Peek() > window * 9 / 10)
            PeakHz = Math.Max(PeakHz, _stamps.Count);
        if (_total == 0) Hint = "Mova o Fortrek… (outros mouses são ignorados)";
        else if (!moving) Hint = "Continue movendo para medir.";
        else Hint = "Medindo…";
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

    public void Dispose() => Stop();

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
