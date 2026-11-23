using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Fortrek.Core.Model;
using Fortrek.Core.Protocol;

/// <summary>
/// Hardware test: assigns a key combo and then a macro (both Scroll Lock only, harmless) to the forward side
/// button, listens to the real keyboard input with a low-level hook while the user presses the button, and restores
/// the original slot and records afterwards.
/// </summary>
internal static class KeyTest
{
    private const int Slot = 4;                 // forward side button
    private const ushort UsageScrollLock = 0x47;
    private const int VkScroll = 0x91;

    private static readonly ConcurrentQueue<(int Vk, bool Down, bool Injected, uint Time)> Events = new();
    private static StreamWriter? _log;

    private static void Log(string s)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {s}";
        Console.WriteLine(line);
        _log?.WriteLine(line);
        _log?.Flush();
    }

    public static async Task RunAsync(bool macroOnly = false, byte macroP1 = Slot)
    {
        _log = new StreamWriter("keytest_log.txt", append: false);
        using var dev = CompxDevice.OpenFirst() ?? throw new InvalidOperationException("Receptor não encontrado.");
        if (!await WaitAwake(dev)) return;

        var slotAddr = 0x60 + 4 * Slot;
        var comboAddr = KeyTables.ComboAddress(Slot);
        var macroAddr = KeyTables.MacroAddress(Slot);
        // original state of this mouse (read in the first run): "forward" button, empty records
        var slotBak = Slot4(ButtonAction.Forward);
        var comboBak = Enumerable.Repeat((byte)0xFF, KeyTables.ComboReadLength).ToArray();
        var macroBak = Enumerable.Repeat((byte)0xFF, 0x40).ToArray();
        var scrollWasOn = (GetKeyState(VkScroll) & 1) != 0;

        var hookThread = StartHook();
        try
        {
            // ---- phase 1: key combo ----
            if (!macroOnly)
            {
            var combo = KeyTables.EncodeCombo(new KeyCombo([new KeyStroke(KeyKind.Key, UsageScrollLock)]));
            await WriteVerified(dev, comboAddr, combo, "atalho");
            await WriteVerified(dev, slotAddr, Slot4(ButtonAction.Combo), "botão = atalho");
            Log(">>> FASE 1: aperte o botão lateral DIANTEIRO uma vez (deve piscar a luz do Scroll Lock).");
            var p1 = await WaitForScrollEvents(2, TimeSpan.FromSeconds(120));
            Report("atalho", p1);
            await Task.Delay(1500);
            }

            // ---- phase 2: macro ----
            var macro = new MacroRecord
            {
                Name = "Teste",
                Events =
                [
                    new(true, KeyKind.Key, UsageScrollLock, 40),
                    new(false, KeyKind.Key, UsageScrollLock, 250),
                    new(true, KeyKind.Key, UsageScrollLock, 40),
                    new(false, KeyKind.Key, UsageScrollLock, 0),
                ],
            };
            await WriteVerified(dev, macroAddr, KeyTables.EncodeMacro(macro), "macro");
            await WriteVerified(dev, slotAddr, Slot4(new ButtonAction(ButtonAction.TypeMacro, macroP1, 1)), $"botão = macro (p1={macroP1})");
            DrainQueue();
            Log(">>> FASE 2: aperte o botão lateral DIANTEIRO mais uma vez (macro: Scroll Lock duas vezes).");
            var p2 = await WaitForScrollEvents(4, TimeSpan.FromMinutes(5));
            Report("macro", p2);
            if (p2.Count >= 3)
                Log($"intervalo soltar→pressionar medido: {p2[2].Time - p2[1].Time} ms (esperado ~250)");
        }
        finally
        {
            Log("Restaurando o botão (mexa o mouse se ele estiver dormindo)...");
            await WaitAwake(dev);
            await WriteVerified(dev, slotAddr, slotBak, "slot original");
            await dev.WriteFlashAsync(comboAddr, comboBak);
            await dev.WriteFlashAsync(macroAddr, macroBak);
            PostThreadMessage(_hookThreadId, 0x0012 /* WM_QUIT */, 0, 0);
            hookThread.Join(2000);
            if (((GetKeyState(VkScroll) & 1) != 0) != scrollWasOn)
            {
                keybd_event((byte)VkScroll, 0x46, 0, 0);
                keybd_event((byte)VkScroll, 0x46, 2, 0);
            }
            Log("Restaurado. Fim do teste.");
            _log?.Dispose();
        }
    }

    private static async Task<bool> WaitAwake(CompxDevice dev)
    {
        Log("Aguardando o mouse acordar (mexa o mouse)...");
        var until = DateTime.UtcNow.AddMinutes(10);
        while (DateTime.UtcNow < until)
        {
            var on = await dev.SimpleCommandAsync(CompxCommand.ReadOnline);
            if (on is not null && on[6] == 1) return true;
            await Task.Delay(500);
        }
        Log("Mouse não acordou.");
        return false;
    }

    private static byte[] Slot4(ButtonAction a)
    {
        var g = new byte[] { a.Type, a.P1, a.P2, 0 };
        g[3] = CompxChecksum.Compute(g, 0, 3);
        return g;
    }

    private static async Task WriteVerified(CompxDevice dev, int addr, byte[] data, string what)
    {
        await dev.WriteFlashAsync(addr, data);
        var back = await dev.ReadFlashAsync(addr, data.Length);
        var ok = back.AsSpan().SequenceEqual(data);
        Log($"{what} @0x{addr:X3}: {Convert.ToHexString(data)} -> {(ok ? "OK" : "FALHOU lido " + Convert.ToHexString(back))}");
        if (!ok) throw new IOException("verificação falhou");
    }

    private static void DrainQueue() { while (Events.TryDequeue(out _)) { } }

    private static async Task<List<(int Vk, bool Down, bool Injected, uint Time)>> WaitForScrollEvents(int count, TimeSpan timeout)
    {
        var got = new List<(int, bool, bool, uint)>();
        var end = DateTime.UtcNow + timeout;
        DateTime? firstAt = null;
        while (DateTime.UtcNow < end)
        {
            while (Events.TryDequeue(out var e))
            {
                Log($"  tecla vk=0x{e.Vk:X2} {(e.Down ? "↓" : "↑")} {(e.Injected ? "(injetada)" : "")} t={e.Time}");
                if (e.Vk == VkScroll && !e.Injected) { got.Add(e); firstAt ??= DateTime.UtcNow; }
            }
            if (got.Count >= count) break;
            if (firstAt is { } f && DateTime.UtcNow - f > TimeSpan.FromSeconds(3)) break;
            await Task.Delay(50);
        }
        return got;
    }

    private static void Report(string what, List<(int Vk, bool Down, bool Injected, uint Time)> ev) =>
        Log(ev.Count == 0
            ? $"RESULTADO {what}: nenhuma tecla recebida"
            : $"RESULTADO {what}: {ev.Count} eventos de Scroll Lock ({string.Join(" ", ev.Select(e => e.Down ? "↓" : "↑"))})");

    // ---------- low-level keyboard hook ----------
    private static uint _hookThreadId;
    private static HookProc? _proc;

    private static Thread StartHook()
    {
        var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            _hookThreadId = GetCurrentThreadId();
            _proc = Callback;
            var h = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _proc, GetModuleHandle(null), 0);
            ready.Set();
            while (GetMessage(out var msg, 0, 0, 0) > 0) { TranslateMessage(ref msg); DispatchMessage(ref msg); }
            UnhookWindowsHookEx(h);
        }) { IsBackground = true };
        t.Start();
        ready.Wait();
        return t;
    }

    private static nint Callback(int code, nint wParam, nint lParam)
    {
        if (code >= 0)
        {
            var k = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            var down = wParam is 0x100 or 0x104;
            if (k.VkCode == VkScroll) Events.Enqueue(((int)k.VkCode, down, (k.Flags & 0x10) != 0, k.Time));
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }

    private delegate nint HookProc(int code, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct { public uint VkCode, ScanCode, Flags, Time; public nint ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg { public nint Hwnd; public uint Message; public nint WParam, LParam; public uint Time; public int X, Y; }

    [DllImport("user32.dll")] private static extern nint SetWindowsHookEx(int id, HookProc proc, nint mod, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint h, int code, nint w, nint l);
    [DllImport("user32.dll")] private static extern int GetMessage(out Msg m, nint hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Msg m);
    [DllImport("user32.dll")] private static extern nint DispatchMessage(ref Msg m);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint msg, nint w, nint l);
    [DllImport("user32.dll")] private static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, nint extra);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern nint GetModuleHandle(string? name);
}
