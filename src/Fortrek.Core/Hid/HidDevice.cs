using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Fortrek.Core.Hid;

public sealed record HidDeviceInfo(
    string Path,
    ushort VendorId,
    ushort ProductId,
    ushort UsagePage,
    ushort Usage,
    int InputReportLength,
    int OutputReportLength,
    int FeatureReportLength,
    string Product)
{
    /// <summary>Interface number parsed from the device path (mi_XX), or -1.</summary>
    public int InterfaceNumber
    {
        get
        {
            var i = Path.IndexOf("mi_", StringComparison.OrdinalIgnoreCase);
            return i >= 0 && int.TryParse(Path.AsSpan(i + 3, 2), System.Globalization.NumberStyles.HexNumber, null, out var n) ? n : -1;
        }
    }

    public override string ToString() =>
        $"{VendorId:X4}:{ProductId:X4} mi={InterfaceNumber} page=0x{UsagePage:X4} usage=0x{Usage:X2} in={InputReportLength} out={OutputReportLength} feat={FeatureReportLength} \"{Product}\"";
}

/// <summary>Minimal Win32 HID device: enumerate, open, write/read reports.</summary>
public sealed class HidDevice : IDisposable
{
    private readonly SafeFileHandle _handle;
    private readonly FileStream _stream;

    public HidDeviceInfo Info { get; }

    private HidDevice(HidDeviceInfo info, SafeFileHandle handle)
    {
        Info = info;
        _handle = handle;
        _stream = new FileStream(handle, FileAccess.ReadWrite, 1, isAsync: true);
    }

    public static IReadOnlyList<HidDeviceInfo> Enumerate(ushort? vendorId = null)
    {
        var result = new List<HidDeviceInfo>();
        HidNative.HidD_GetHidGuid(out var guid);
        var set = HidNative.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, HidNative.DIGCF_PRESENT | HidNative.DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
        try
        {
            var data = new HidNative.SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<HidNative.SP_DEVICE_INTERFACE_DATA>() };
            for (var index = 0; HidNative.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data); index++)
            {
                var path = GetDevicePath(set, ref data);
                if (path is null) continue;
                if (vendorId is { } v && !path.Contains($"vid_{v:x4}", StringComparison.OrdinalIgnoreCase)) continue;
                var info = TryGetInfo(path);
                if (info is not null) result.Add(info);
            }
        }
        finally
        {
            HidNative.SetupDiDestroyDeviceInfoList(set);
        }
        return result;
    }

    private static string? GetDevicePath(IntPtr set, ref HidNative.SP_DEVICE_INTERFACE_DATA data)
    {
        HidNative.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out var size, IntPtr.Zero);
        if (size <= 0) return null;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W: 8 on x64, 6 on x86.
            Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
            if (!HidNative.SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, size, out _, IntPtr.Zero)) return null;
            return Marshal.PtrToStringUni(buffer + 4);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static HidDeviceInfo? TryGetInfo(string path)
    {
        // Access 0 lets us query attributes even for mouse/keyboard collections Windows keeps exclusive.
        using var handle = HidNative.CreateFile(path, 0, HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE, IntPtr.Zero, HidNative.OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid) return null;
        var attr = new HidNative.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HidNative.HIDD_ATTRIBUTES>() };
        if (!HidNative.HidD_GetAttributes(handle, ref attr)) return null;
        var caps = new HidNative.HIDP_CAPS { Reserved = new ushort[17] };
        if (HidNative.HidD_GetPreparsedData(handle, out var pre))
        {
            try { HidNative.HidP_GetCaps(pre, ref caps); }
            finally { HidNative.HidD_FreePreparsedData(pre); }
        }
        var product = string.Empty;
        var buf = new byte[256];
        if (HidNative.HidD_GetProductString(handle, buf, buf.Length))
            product = Encoding.Unicode.GetString(buf).TrimEnd('\0');
        return new HidDeviceInfo(path, attr.VendorID, attr.ProductID, caps.UsagePage, caps.Usage,
            caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength, product);
    }

    public static HidDevice Open(HidDeviceInfo info)
    {
        var handle = HidNative.CreateFile(info.Path, HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
            HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE, IntPtr.Zero, HidNative.OPEN_EXISTING,
            HidNative.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new IOException($"Não foi possível abrir o dispositivo HID (erro {Marshal.GetLastWin32Error()}).");
        HidNative.HidD_SetNumInputBuffers(handle, 64);
        return new HidDevice(info, handle);
    }

    public void FlushInput() => HidNative.HidD_FlushQueue(_handle);

    public async Task WriteAsync(byte[] report, CancellationToken ct = default)
    {
        var len = Math.Max(report.Length, Info.OutputReportLength);
        var buffer = report.Length == len ? report : PadTo(report, len);
        await _stream.WriteAsync(buffer, ct).ConfigureAwait(false);
    }

    /// <summary>Reads one input report, or null on timeout.</summary>
    public async Task<byte[]?> ReadAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        var buffer = new byte[Math.Max(Info.InputReportLength, 64)];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            var n = await _stream.ReadAsync(buffer.AsMemory(0, Math.Max(Info.InputReportLength, 1)), cts.Token).ConfigureAwait(false);
            return n <= 0 ? null : buffer[..n];
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private static byte[] PadTo(byte[] src, int len)
    {
        var b = new byte[len];
        Array.Copy(src, b, Math.Min(src.Length, len));
        return b;
    }

    public void Dispose()
    {
        _stream.Dispose();
        _handle.Dispose();
    }
}
