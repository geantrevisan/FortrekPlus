using HidSharp;
using HidSharp.Reports;

namespace Fortrek.Core.Hid;

/// <summary>
/// HID device on Linux (hidraw) and macOS (IOKit) through HidSharp. Each HidSharp device is one HID interface;
/// usage page and report lengths are taken from the collection that owns the vendor reports, so the values match
/// what Windows reports for the same top-level collection.
/// </summary>
internal sealed class PortableHidDevice : HidDevice
{
    private readonly HidStream _stream;

    private PortableHidDevice(HidDeviceInfo info, HidStream stream) : base(info) => _stream = stream;

    public static IReadOnlyList<HidDeviceInfo> EnumeratePortable(ushort? vendorId)
    {
        var result = new List<HidDeviceInfo>();
        IEnumerable<HidSharp.HidDevice> devices;
        try
        {
            devices = DeviceList.Local.GetHidDevices(vendorId, null, null, null).ToList();
        }
        catch (Exception)
        {
            return result;
        }
        foreach (var d in devices)
        {
            var info = TryGetInfo(d);
            if (info is not null) result.AddRange(info);
        }
        return result;
    }

    /// <summary>One entry per top-level collection, like Windows does.</summary>
    private static IEnumerable<HidDeviceInfo>? TryGetInfo(HidSharp.HidDevice d)
    {
        string product;
        try { product = d.GetProductName() ?? ""; } catch { product = ""; }

        ReportDescriptor? desc = null;
        try { desc = d.GetReportDescriptor(); } catch { /* no access to the descriptor */ }

        var list = new List<HidDeviceInfo>();
        if (desc is not null)
        {
            foreach (var item in desc.DeviceItems)
            {
                var usage = item.Usages.GetAllValues().FirstOrDefault();
                var page = (ushort)(usage >> 16);
                var id = (ushort)(usage & 0xFFFF);
                var input = item.InputReports.Select(r => r.Length).DefaultIfEmpty(0).Max();
                var output = item.OutputReports.Select(r => r.Length).DefaultIfEmpty(0).Max();
                var feature = item.FeatureReports.Select(r => r.Length).DefaultIfEmpty(0).Max();
                list.Add(new HidDeviceInfo(d.DevicePath, (ushort)d.VendorID, (ushort)d.ProductID, page, id, input, output, feature, product));
            }
        }
        if (list.Count == 0)
        {
            int Safe(Func<int> f) { try { return f(); } catch { return 0; } }
            list.Add(new HidDeviceInfo(d.DevicePath, (ushort)d.VendorID, (ushort)d.ProductID, 0, 0,
                Safe(d.GetMaxInputReportLength), Safe(d.GetMaxOutputReportLength), Safe(d.GetMaxFeatureReportLength), product));
        }
        return list;
    }

    public static PortableHidDevice OpenPortable(HidDeviceInfo info)
    {
        var device = DeviceList.Local.GetHidDevices(info.VendorId, info.ProductId, null, null)
                         .FirstOrDefault(d => d.DevicePath == info.Path)
                     ?? throw new IOException("Dispositivo HID não encontrado.");
        try
        {
            var stream = device.Open();
            return new PortableHidDevice(info, stream);
        }
        catch (Exception e) when (e is not IOException)
        {
            throw new IOException(OperatingSystem.IsLinux()
                ? $"Sem permissão para abrir {info.Path}. Instale a regra udev (scripts/install-linux.sh) e reconecte o receptor."
                : $"Não foi possível abrir o dispositivo HID: {e.Message}", e);
        }
    }

    public override void FlushInput()
    {
        var buf = new byte[Math.Max(Info.InputReportLength, 64)];
        _stream.ReadTimeout = 1;
        for (var i = 0; i < 64; i++)
        {
            try
            {
                if (_stream.Read(buf, 0, buf.Length) <= 0) break;
            }
            catch (TimeoutException)
            {
                break;
            }
        }
    }

    public override Task WriteAsync(byte[] report, CancellationToken ct = default)
    {
        var buffer = PadTo(report, Info.OutputReportLength);
        return Task.Run(() => _stream.Write(buffer, 0, buffer.Length), ct);
    }

    public override Task<byte[]?> ReadAsync(TimeSpan timeout, CancellationToken ct = default) => Task.Run(() =>
    {
        var buffer = new byte[Math.Max(Info.InputReportLength, 64)];
        _stream.ReadTimeout = Math.Max(1, (int)timeout.TotalMilliseconds);
        try
        {
            var n = _stream.Read(buffer, 0, buffer.Length);
            return n <= 0 ? null : buffer[..n];
        }
        catch (TimeoutException)
        {
            return null;
        }
    }, ct);

    public override void Dispose() => _stream.Dispose();
}
