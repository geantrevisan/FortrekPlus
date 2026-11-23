using System.Runtime.InteropServices;
using Fortrek.Core.Hid;
using Microsoft.Win32.SafeHandles;

/// <summary>
/// Read-only: listens on every vendor-defined (usage page ≥ 0xFF00) HID interface of VID 3554 while the user presses
/// the dock's light button, and reads feature reports before and after. Never opens keyboard/mouse/consumer
/// collections, so no typing is captured.
/// </summary>
internal static class DockWatch
{
    public static async Task RunAsync(int seconds)
    {
        var devs = HidDevice.Enumerate(0x3554).Where(d => d.UsagePage >= 0xFF00).ToList();
        var opened = new List<(HidDeviceInfo Info, SafeFileHandle H)>();
        foreach (var d in devs)
        {
            var h = CreateFile(d.Path, 0xC0000000, 3, 0, 3, 0x40000000, 0);
            if (h.IsInvalid) h = CreateFile(d.Path, 0, 3, 0, 3, 0x40000000, 0); // no access: features only
            Console.WriteLine($"{(h.IsInvalid ? "FALHOU " : "aberto ")} {d}");
            if (!h.IsInvalid) opened.Add((d, h));
        }

        void Features(string when)
        {
            foreach (var (info, h) in opened.Where(o => o.Info.FeatureReportLength > 0))
                for (var id = 0; id < 16; id++)
                {
                    var buf = new byte[info.FeatureReportLength];
                    buf[0] = (byte)id;
                    if (HidD_GetFeature(h, buf, buf.Length))
                        Console.WriteLine($"[{when}] feature {info.ProductId:X4} page {info.UsagePage:X4} id {id}: {Convert.ToHexString(buf)}");
                }
        }

        Features("antes");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        Console.WriteLine($">>> {DateTime.Now:HH:mm:ss} Aperte o botão da base algumas vezes ({seconds}s).");
        var readers = opened.Where(o => o.Info.InputReportLength > 0).Select(o => Task.Run(async () =>
        {
            using var fs = new FileStream(o.H, FileAccess.Read, 1, true);
            var buf = new byte[o.Info.InputReportLength];
            try
            {
                while (true)
                {
                    var n = await fs.ReadAsync(buf, cts.Token);
                    if (n > 0) Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {o.Info.ProductId:X4} page {o.Info.UsagePage:X4}: {Convert.ToHexString(buf, 0, n)}");
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Console.WriteLine($"{o.Info.ProductId:X4} page {o.Info.UsagePage:X4}: {e.GetType().Name}"); }
        })).ToArray();
        await Task.WhenAll(readers);
        Features("depois");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint sa, uint disp, uint flags, nint tmpl);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
}
