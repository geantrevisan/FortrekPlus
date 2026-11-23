using Fortrek.Core.Protocol;

/// <summary>
/// Hardware test: toggles the main light (0xA7) and the DPI indicator (0x52) in several ways to find out which write
/// the firmware applies immediately. Ends with everything off (the user's choice in the app).
/// </summary>
internal static class LightTest
{
    public static async Task RunAsync()
    {
        using var dev = CompxDevice.OpenFirst() ?? throw new InvalidOperationException("Receptor não encontrado.");
        Console.WriteLine("Aguardando o mouse acordar (mexa o mouse)...");
        var until = DateTime.UtcNow.AddMinutes(5);
        while (true)
        {
            var on = await dev.SimpleCommandAsync(CompxCommand.ReadOnline);
            if (on is not null && on[6] == 1) break;
            if (DateTime.UtcNow > until) { Console.WriteLine("Mouse não acordou."); return; }
            await Task.Delay(500);
        }

        async Task Phase(int n, string what, bool flag, byte value, bool sendConfig = false)
        {
            dev.LengthFlag = flag;
            var pair = new byte[] { value, CompxChecksum.Pair(value) };
            var r1 = await dev.TransactAsync(CompxCommand.WriteFlash, 0xA7, 2, pair);
            var r2 = await dev.TransactAsync(CompxCommand.WriteFlash, 0x52, 2, pair);
            byte[]? r3 = null;
            if (sendConfig) r3 = await dev.SimpleCommandAsync(CompxCommand.SetCurrentConfig);
            dev.LengthFlag = false;
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} FASE {n}: {what} -> resp {Hex(r1)} | {Hex(r2)}{(sendConfig ? " | cfg " + Hex(r3) : "")}");
            await Task.Delay(8000);
        }

        await Phase(1, "LIGAR, gravação normal", false, 1);
        await Phase(2, "DESLIGAR, gravação normal", false, 0);
        await Phase(3, "LIGAR, com bit 0x80", true, 1);
        await Phase(4, "DESLIGAR, com bit 0x80", true, 0);
        await Phase(5, "LIGAR, normal + comando 0x0F", false, 1, sendConfig: true);
        await Phase(6, "DESLIGAR, normal + comando 0x0F", false, 0, sendConfig: true);
        var back = await dev.ReadFlashAsync(0xA7, 2);
        var back2 = await dev.ReadFlashAsync(0x52, 2);
        Console.WriteLine($"Fim. Flash 0xA7={Convert.ToHexString(back)} 0x52={Convert.ToHexString(back2)} (deve ser 0055 = desligado)");
    }

    private static string Hex(byte[]? b) => b is null ? "(sem resposta)" : Convert.ToHexString(b);
}
