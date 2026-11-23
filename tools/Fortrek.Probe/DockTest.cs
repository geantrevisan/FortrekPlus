using Fortrek.Core.Protocol;

/// <summary>
/// Hardware test (writes): tries the vendor receiver-light commands from HIDUsb.dll on the 2.4G receiver —
/// Set4KDongleRGB (0x14, 10 data bytes) and SetDongleRGBBarMode (0x18, 6 data bytes) — with and without the 0x80
/// length flag, 8 s per phase, so the user can see which one changes the dock's light bar.
/// </summary>
internal static class DockTest
{
    public static async Task RunAsync()
    {
        using var dev = CompxDevice.OpenFirst() ?? throw new InvalidOperationException("Receptor não encontrado.");
        Console.WriteLine(dev.Info);

        async Task Phase(int n, string what, byte cmd, byte[] data, bool flag)
        {
            dev.LengthFlag = flag;
            var r = await dev.TransactAsync((CompxCommand)cmd, 0, (byte)data.Length, data);
            dev.LengthFlag = false;
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} FASE {n}: {what} -> {(r is null ? "(sem resposta)" : Convert.ToHexString(r))}");
            await Task.Delay(8000);
        }

        var zeros10 = new byte[10];
        var red10 = new byte[] { 1, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0 };
        await Phase(1, "0x14 tudo zero", 0x14, zeros10, false);
        await Phase(2, "0x14 tudo zero, bit 0x80", 0x14, zeros10, true);
        await Phase(3, "0x18 modo 0", 0x18, new byte[6], false);
        await Phase(4, "0x18 modo 0, bit 0x80", 0x18, new byte[6], true);
        await Phase(5, "0x14 vermelho (1,FF,0,0)", 0x14, red10, false);
        await Phase(6, "0x14 vermelho, bit 0x80", 0x14, red10, true);
        await Phase(7, "0x18 modo 1 vermelho", 0x18, new byte[] { 1, 1, 0xFF, 0, 0, 0 }, false);
        await Phase(8, "0x18 modo 1 vermelho, bit 0x80", 0x18, new byte[] { 1, 1, 0xFF, 0, 0, 0 }, true);
        foreach (var flag in new[] { false, true })
            foreach (var c in new byte[] { 0x15, 0x19 })
            {
                dev.LengthFlag = flag;
                var r = await dev.TransactAsync((CompxCommand)c, 0, 0, Array.Empty<byte>());
                Console.WriteLine($"leitura 0x{c:X2} flag={flag}: {(r is null ? "(sem resposta)" : Convert.ToHexString(r))}");
            }
        dev.LengthFlag = false;
        var online = await dev.SimpleCommandAsync(CompxCommand.ReadOnline);
        Console.WriteLine($"receptor ainda responde: {(online is null ? "NÃO" : Convert.ToHexString(online))}");
    }
}
