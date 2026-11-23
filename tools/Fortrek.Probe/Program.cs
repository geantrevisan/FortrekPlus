using System.Text.Json;
using Fortrek.Core.Hid;
using Fortrek.Core.Protocol;

// Read-only diagnostics.
//   Fortrek.Probe                 -> list interfaces, status, dump flash 0..0x100
//   Fortrek.Probe <start> <len>   -> dump a flash range (hex)
//   Fortrek.Probe decode <file>   -> decode a dump offline and verify round-trip
if (args.Length >= 1 && args[0] == "keytest") { await KeyTest.RunAsync(macroOnly: args.Length > 1 && args[1] == "macro", macroP1: args.Length > 2 ? byte.Parse(args[2]) : (byte)4); return; }
if (args.Length == 1 && args[0] == "lighttest") { await LightTest.RunAsync(); return; }
if (args.Length == 1 && args[0] == "dock") { await DockProbe.RunAsync(); return; }
if (args.Length >= 1 && args[0] == "dockwatch") { await DockWatch.RunAsync(args.Length > 1 ? int.Parse(args[1]) : 45); return; }
if (args.Length == 1 && args[0] == "docktest") { await DockTest.RunAsync(); return; }

if (args.Length == 2 && args[0] == "decode")
{
    var img = File.ReadAllBytes(args[1]);
    var codec = new DpiCodec();
    var s = FlashLayout.Decode(img, codec);
    Console.WriteLine(JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
    var re = FlashLayout.Encode(s, codec, img);
    var diff = FlashLayout.ChangedGroups(img, re).ToList();
    Console.WriteLine(diff.Count == 0 ? "Round-trip OK (nenhuma diferença)." : "Diferenças: " + string.Join(", ", diff.Select(d => $"0x{d.Address:X2}")));
    return;
}

if (args.Length >= 1 && args[0] == "watch")
{
    // Live diff of the config flash: change ONE option in the original app and see which bytes move.
    //   watch [seconds] [full]   full = also shortcuts (0x100..0x2FF) and the first macro (0x300..0x47F)
    var seconds = args.Length > 1 ? int.Parse(args[1]) : 120;
    var full = args.Contains("full");
    var ranges = full ? new[] { (0x000, 0xC0), (0x100, 0x200), (0x300, 0x180) } : new[] { (0x000, 0xC0) };
    using var wdev = CompxDevice.OpenFirst() ?? throw new InvalidOperationException("Receptor não encontrado.");
    var log = File.AppendText("watch_log.txt");
    log.AutoFlush = true;
    void Out(string s) { Console.WriteLine(s); log.WriteLine(s); }

    async Task<Dictionary<int, byte[]>?> Snapshot()
    {
        var on = await wdev.SimpleCommandAsync(CompxCommand.ReadOnline);
        if (on is null || on[6] != 1) return null;
        var map = new Dictionary<int, byte[]>();
        try
        {
            foreach (var (a, n) in ranges) map[a] = await wdev.ReadFlashAsync(a, n);
        }
        catch (TimeoutException) { return null; }
        return map;
    }

    Dictionary<int, byte[]>? prev = null;
    var stop = DateTime.UtcNow.AddSeconds(seconds);
    Out($"--- watch {DateTime.Now:HH:mm:ss} ({seconds}s{(full ? ", full" : "")}) — mantenha o mouse acordado ---");
    while (DateTime.UtcNow < stop)
    {
        var cur = await Snapshot();
        if (cur is null) { await Task.Delay(700); continue; }
        if (prev is null)
        {
            prev = cur;
            File.WriteAllBytes("watch_base.bin", cur[0]);
            Out($"{DateTime.Now:HH:mm:ss} base capturada");
        }
        foreach (var (a, bytes) in cur)
        {
            var old = prev[a];
            var changed = Enumerable.Range(0, bytes.Length).Where(i => bytes[i] != old[i]).ToList();
            if (changed.Count == 0) continue;
            var lo = changed.Min(); var hi = changed.Max();
            Out($"{DateTime.Now:HH:mm:ss} 0x{a + lo:X3}..0x{a + hi:X3}: {Convert.ToHexString(old, lo, hi - lo + 1)} -> {Convert.ToHexString(bytes, lo, hi - lo + 1)}");
        }
        prev = cur;
        await Task.Delay(700);
    }
    return;
}

if (args.Length == 1 && args[0] == "battwatch")
{
    // Prints raw battery responses from every command interface every 2 s for 90 s.
    var end = DateTime.UtcNow.AddSeconds(90);
    while (DateTime.UtcNow < end)
    {
        foreach (var info in CompxDevice.FindCandidates().ToList())
        {
            try
            {
                using var d2 = CompxDevice.Open(info);
                var on = await d2.SimpleCommandAsync(CompxCommand.ReadOnline);
                var b = await d2.SimpleCommandAsync(CompxCommand.ReadBattery);
                Console.WriteLine($"{DateTime.Now:HH:mm:ss} {info.ProductId:X4} online={(on is null ? "-" : Convert.ToHexString(on, 6, 4))} batt={(b is null ? "-" : Convert.ToHexString(b, 6, 6))}");
            }
            catch (Exception e) { Console.WriteLine($"{info.ProductId:X4} erro: {e.Message}"); }
        }
        await Task.Delay(2000);
    }
    return;
}

if (args.Length == 1 && args[0] == "writetest")
{
    // Writes DPI stage 1 = 450, reads back, restores the original group and verifies.
    using var wdev = CompxDevice.OpenFirst() ?? throw new InvalidOperationException("Receptor não encontrado.");
    Console.WriteLine("Aguardando o mouse acordar (mexa o mouse)...");
    var until = DateTime.UtcNow.AddSeconds(90);
    while (true)
    {
        var on = await wdev.SimpleCommandAsync(CompxCommand.ReadOnline);
        if (on is not null && on[6] == 1) break;
        if (DateTime.UtcNow > until) { Console.WriteLine("Mouse não acordou."); return; }
        await Task.Delay(500);
    }
    var codec = new DpiCodec();
    var original = await wdev.ReadFlashAsync(0x0C, 4);
    Console.WriteLine($"original 0x0C: {Convert.ToHexString(original)} = {codec.Decode(original[0], original[2])} DPI");
    var (x, y, f) = codec.Encode(450);
    var grp = new byte[] { x, y, f, 0 };
    grp[3] = CompxChecksum.Compute(grp, 0, 3);
    await wdev.WriteFlashAsync(0x0C, grp);
    var back = await wdev.ReadFlashAsync(0x0C, 4);
    Console.WriteLine($"gravado {Convert.ToHexString(grp)} lido {Convert.ToHexString(back)} = {codec.Decode(back[0], back[2])} DPI -> {(back.AsSpan().SequenceEqual(grp) ? "OK" : "FALHOU")}");
    await Task.Delay(300);
    await wdev.WriteFlashAsync(0x0C, original);
    var restored = await wdev.ReadFlashAsync(0x0C, 4);
    Console.WriteLine($"restaurado {Convert.ToHexString(restored)} -> {(restored.AsSpan().SequenceEqual(original) ? "OK" : "FALHOU")}");
    return;
}

foreach (var d in HidDevice.Enumerate(CompxDevice.VendorId))
    Console.WriteLine(d);

using var dev = CompxDevice.OpenFirst();
if (dev is null)
{
    Console.WriteLine("Nenhuma interface de comando encontrada.");
    return;
}
Console.WriteLine($"\nAberto: {dev.Info}");

static string Hex(byte[]? b) => b is null ? "(sem resposta)" : Convert.ToHexString(b);

Console.WriteLine($"online : {Hex(await dev.SimpleCommandAsync(CompxCommand.ReadOnline))}");
Console.WriteLine($"battery: {Hex(await dev.SimpleCommandAsync(CompxCommand.ReadBattery))}");
Console.WriteLine($"version: {Hex(await dev.SimpleCommandAsync(CompxCommand.ReadVersion))}");
Console.WriteLine($"config : {Hex(await dev.SimpleCommandAsync(CompxCommand.ReadConfig))}");

var start = args.Length > 0 ? Convert.ToInt32(args[0], 16) : 0;
var len = args.Length > 1 ? Convert.ToInt32(args[1], 16) : 0x100;
try
{
    var flash = await dev.ReadFlashAsync(start, len);
    File.WriteAllBytes($"flash_{start:X4}_{len:X}.bin", flash);
    for (var i = 0; i < flash.Length; i += 16)
        Console.WriteLine($"{start + i:X4}: {Convert.ToHexString(flash, i, Math.Min(16, flash.Length - i))}");
}
catch (Exception e)
{
    Console.WriteLine("Erro lendo flash: " + e.Message);
}
