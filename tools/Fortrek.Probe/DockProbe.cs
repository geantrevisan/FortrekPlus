using Fortrek.Core.Hid;
using Fortrek.Core.Protocol;

/// <summary>
/// Read-only probe of the receiver/dock lighting (vendor HIDUsb: Get4KDongleRGBValue = 0x15,
/// GetDongleRGBBarMode = 0x19). Prints the raw responses.
/// </summary>
internal static class DockProbe
{
    public static async Task RunAsync()
    {
        using var dev = CompxDevice.OpenFirst() ?? throw new InvalidOperationException("Receptor não encontrado.");
        Console.WriteLine(dev.Info);
        foreach (var flag in new[] { false, true })
        foreach (var cmd in new byte[] { 0x15, 0x19 })
        {
            dev.LengthFlag = flag;
            var r = await dev.TransactAsync((CompxCommand)cmd, 0, 0, Array.Empty<byte>());
            Console.WriteLine($"cmd 0x{cmd:X2} flag={flag}: {(r is null ? "(sem resposta)" : Convert.ToHexString(r))}");
        }
    }
}
