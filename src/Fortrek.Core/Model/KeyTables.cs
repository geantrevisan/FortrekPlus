using System.Text;
using Fortrek.Core.Protocol;

namespace Fortrek.Core.Model;

/// <summary>Event source type stored in the low nibble of a combo/macro event's first byte.</summary>
public enum KeyKind : byte
{
    /// <summary>Modifier; code is the HID modifier bit (1 LCtrl, 2 LShift, 4 LAlt, 8 LWin, 0x10.. right side).</summary>
    Modifier = 0,
    /// <summary>Keyboard key; code is the HID keyboard usage (A = 0x04).</summary>
    Key = 1,
    /// <summary>Consumer control (media); code is the consumer usage (0xCD play/pause).</summary>
    Consumer = 2,
    /// <summary>Mouse button; code 1 left, 2 right, 4 middle, 8 back, 0x10 forward.</summary>
    Mouse = 4,
}

public readonly record struct KeyStroke(KeyKind Kind, ushort Code);

/// <summary>Up to three keys pressed together (keys pressed in order, released in reverse).</summary>
public sealed class KeyCombo : IEquatable<KeyCombo>
{
    public const int MaxKeys = 3;

    public KeyCombo() { }
    public KeyCombo(IEnumerable<KeyStroke> keys) => Keys = keys.Take(MaxKeys).ToList();

    public List<KeyStroke> Keys { get; set; } = [];

    public bool Equals(KeyCombo? other) => other is not null && Keys.SequenceEqual(other.Keys);
    public override bool Equals(object? obj) => Equals(obj as KeyCombo);
    public override int GetHashCode() => Keys.Aggregate(17, (h, k) => h * 31 + k.GetHashCode());
    public override string ToString() => string.Join("+", Keys.Select(KeyNames.Name));
}

/// <summary>One macro step: press or release, followed by a delay (ms) before the next step.</summary>
public readonly record struct MacroEvent(bool Press, KeyKind Kind, ushort Code, ushort DelayMs);

public sealed class MacroRecord : IEquatable<MacroRecord>
{
    public const int MaxEvents = 70;
    public const int MaxNameBytes = 30;

    public string Name { get; set; } = "Macro";
    public List<MacroEvent> Events { get; set; } = [];

    public MacroRecord Clone() => new() { Name = Name, Events = [.. Events] };
    public bool Equals(MacroRecord? other) => other is not null && Name == other.Name && Events.SequenceEqual(other.Events);
    public override bool Equals(object? obj) => Equals(obj as MacroRecord);
    public override int GetHashCode() => HashCode.Combine(Name, Events.Count);
}

/// <summary>
/// Flash encoding of the key-combo table (0x100 + 0x20*i) and macro records (0x300 + 0x180*i), recovered from
/// HIDUsb.dll's ProtocolDataUpdate. The table index equals the button slot index.
/// </summary>
public static class KeyTables
{
    public const int ComboBase = 0x100, ComboStride = 0x20;
    public const int MacroBase = 0x300, MacroStride = 0x180;
    public const byte Press = 0x80, Release = 0x40;

    public static int ComboAddress(int slot) => ComboBase + ComboStride * slot;
    public static int MacroAddress(int slot) => MacroBase + MacroStride * slot;

    /// <summary>[n, (flag|kind, codeLo, codeHi) × n, chk] with n = 2 × keys; chk covers the count byte.</summary>
    public static byte[] EncodeCombo(KeyCombo combo)
    {
        var keys = combo.Keys.Take(KeyCombo.MaxKeys).ToList();
        if (keys.Count == 0) throw new ArgumentException("Combinação vazia.");
        var n = keys.Count * 2;
        var buf = new byte[3 * n + 2];
        buf[0] = (byte)n;
        var p = 1;
        foreach (var k in keys) Put(k, Press);
        for (var i = keys.Count - 1; i >= 0; i--) Put(keys[i], Release);
        buf[p] = CompxChecksum.Compute(buf, 0, p);
        return buf;

        void Put(KeyStroke k, byte flag)
        {
            buf[p++] = (byte)(flag | (byte)k.Kind);
            buf[p++] = (byte)k.Code;
            buf[p++] = (byte)(k.Code >> 8);
        }
    }

    public static KeyCombo? DecodeCombo(ReadOnlySpan<byte> b)
    {
        if (b.Length < 2) return null;
        int n = b[0];
        if (n is < 2 or > 6 || n % 2 != 0 || b.Length < 3 * n + 2) return null;
        if (b[3 * n + 1] != CompxChecksum.Compute(b, 0, 3 * n + 1)) return null;
        var keys = new List<KeyStroke>();
        for (var i = 0; i < n; i++)
        {
            var e = b.Slice(1 + 3 * i, 3);
            if ((e[0] & Press) != 0) keys.Add(new KeyStroke((KeyKind)(e[0] & 0x0F), (ushort)(e[1] | e[2] << 8)));
        }
        return keys.Count == 0 ? null : new KeyCombo(keys);
    }

    /// <summary>Bytes to read for a combo slot.</summary>
    public const int ComboReadLength = 20;

    /// <summary>[nameLen, name[30], N, (flag|kind, codeLo, codeHi, delayHi, delayLo) × N, chk]; chk covers N and the events.</summary>
    public static byte[] EncodeMacro(MacroRecord m)
    {
        var events = m.Events.Take(MacroRecord.MaxEvents).ToList();
        if (events.Count == 0) throw new ArgumentException("Macro vazia.");
        var buf = new byte[0x21 + 5 * events.Count];
        Array.Fill(buf, (byte)0xFF, 1, MacroRecord.MaxNameBytes);
        var name = Encoding.ASCII.GetBytes(SafeName(m.Name));
        buf[0] = (byte)name.Length;
        name.CopyTo(buf, 1);
        buf[0x1F] = (byte)events.Count;
        var p = 0x20;
        foreach (var e in events)
        {
            buf[p++] = (byte)((e.Press ? Press : Release) | ((byte)e.Kind & 0x0F));
            buf[p++] = (byte)e.Code;
            buf[p++] = (byte)(e.Code >> 8);
            buf[p++] = (byte)(e.DelayMs >> 8);
            buf[p++] = (byte)e.DelayMs;
        }
        buf[p] = CompxChecksum.Compute(buf, 0x1F, p);
        return buf;
    }

    /// <summary>Header length to read first; the full record is <see cref="MacroLength"/>.</summary>
    public const int MacroHeaderLength = 0x20;
    public static int MacroLength(int events) => 0x21 + 5 * events;

    public static MacroRecord? DecodeMacro(ReadOnlySpan<byte> b)
    {
        if (b.Length < 0x21) return null;
        int count = b[0x1F];
        if (count is 0 or > MacroRecord.MaxEvents || b.Length < MacroLength(count)) return null;
        var end = 0x20 + 5 * count;
        if (b[end] != CompxChecksum.Compute(b, 0x1F, end)) return null;
        var len = Math.Min((int)b[0], MacroRecord.MaxNameBytes);
        var m = new MacroRecord { Name = Encoding.Latin1.GetString(b.Slice(1, len)) };
        for (var i = 0; i < count; i++)
        {
            var e = b.Slice(0x20 + 5 * i, 5);
            m.Events.Add(new MacroEvent((e[0] & Press) != 0, (KeyKind)(e[0] & 0x0F),
                (ushort)(e[1] | e[2] << 8), (ushort)(e[3] << 8 | e[4])));
        }
        return m;
    }

    /// <summary>ASCII-only name of at most 30 characters (the firmware stores the name as 8-bit text).</summary>
    public static string SafeName(string name)
    {
        var sb = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (c is >= ' ' and <= '~') sb.Append(c);
            if (sb.Length == MacroRecord.MaxNameBytes) break;
        }
        return sb.Length == 0 ? "Macro" : sb.ToString();
    }
}
