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

/// <summary>
/// A HID interface that can send output reports and receive input reports. Windows uses hid.dll directly
/// (<see cref="WindowsHidDevice"/>); Linux (hidraw) and macOS (IOKit) go through HidSharp (<see cref="PortableHidDevice"/>).
/// </summary>
public abstract class HidDevice : IDisposable
{
    public HidDeviceInfo Info { get; }

    protected HidDevice(HidDeviceInfo info) => Info = info;

    public static IReadOnlyList<HidDeviceInfo> Enumerate(ushort? vendorId = null) =>
        OperatingSystem.IsWindows() ? WindowsHidDevice.EnumerateWin32(vendorId) : PortableHidDevice.EnumeratePortable(vendorId);

    public static HidDevice Open(HidDeviceInfo info) =>
        OperatingSystem.IsWindows() ? WindowsHidDevice.OpenWin32(info) : PortableHidDevice.OpenPortable(info);

    /// <summary>Discards input reports already queued by the OS.</summary>
    public abstract void FlushInput();

    /// <summary>Sends one output report (first byte = report ID), padded to the device's output report length.</summary>
    public abstract Task WriteAsync(byte[] report, CancellationToken ct = default);

    /// <summary>Reads one input report (first byte = report ID), or null on timeout.</summary>
    public abstract Task<byte[]?> ReadAsync(TimeSpan timeout, CancellationToken ct = default);

    protected static byte[] PadTo(byte[] src, int len)
    {
        if (src.Length >= len) return src;
        var b = new byte[len];
        Array.Copy(src, b, src.Length);
        return b;
    }

    public abstract void Dispose();
}
