namespace Fortrek.Core.Model;

/// <summary>Windows virtual-key ↔ HID usage mapping and display names for combos and macros.</summary>
public static class KeyNames
{
    private static readonly Dictionary<int, (ushort Usage, string Name)> ByVk = Build();
    private static readonly Dictionary<ushort, string> NameByUsage = ByVk.Values
        .GroupBy(v => v.Usage).ToDictionary(g => g.Key, g => g.First().Name);

    /// <summary>Modifier bits (HID): left side 1/2/4/8, right side 0x10/0x20/0x40/0x80.</summary>
    public static ushort? ModifierBit(int vk, bool combo) => vk switch
    {
        0x11 or 0xA2 => 0x01,                         // Ctrl / LCtrl
        0x10 or 0xA0 => 0x02,                         // Shift / LShift
        0x12 or 0xA4 => 0x04,                         // Alt / LAlt
        0x5B => 0x08,                                 // LWin
        0xA3 => combo ? (ushort)0x01 : (ushort)0x10,  // RCtrl (combos only know the left modifiers)
        0xA1 => combo ? (ushort)0x02 : (ushort)0x20,
        0xA5 => combo ? (ushort)0x04 : (ushort)0x40,
        0x5C => combo ? (ushort)0x08 : (ushort)0x80,
        _ => null,
    };

    /// <summary>Converts a Windows virtual-key code to a key stroke, or null when the key has no HID equivalent here.</summary>
    public static KeyStroke? FromVirtualKey(int vk, bool combo = false)
    {
        if (ModifierBit(vk, combo) is { } bit) return new KeyStroke(KeyKind.Modifier, bit);
        return ByVk.TryGetValue(vk, out var v) ? new KeyStroke(KeyKind.Key, v.Usage) : null;
    }

    public static string Name(KeyStroke k) => k.Kind switch
    {
        KeyKind.Modifier => k.Code switch
        {
            0x01 => "Ctrl", 0x02 => "Shift", 0x04 => "Alt", 0x08 => "Win",
            0x10 => "Ctrl dir.", 0x20 => "Shift dir.", 0x40 => "Alt Gr", 0x80 => "Win dir.",
            _ => $"Mod {k.Code:X2}",
        },
        KeyKind.Key => NameByUsage.TryGetValue(k.Code, out var n) ? n : $"Tecla {k.Code:X2}",
        KeyKind.Consumer => ConsumerName(k.Code),
        KeyKind.Mouse => k.Code switch
        {
            0x01 => "Clique esquerdo", 0x02 => "Clique direito", 0x04 => "Clique do meio", 0x08 => "Voltar", 0x10 => "Avançar",
            _ => $"Mouse {k.Code:X2}",
        },
        _ => $"{k.Kind} {k.Code:X}",
    };

    public static string ConsumerName(ushort usage) => usage switch
    {
        0xCD => "Reproduzir/pausar", 0xB5 => "Próxima faixa", 0xB6 => "Faixa anterior", 0xB7 => "Parar",
        0xE2 => "Mudo", 0xE9 => "Aumentar volume", 0xEA => "Abaixar volume",
        0x183 => "Player de mídia", 0x18A => "E-mail", 0x192 => "Calculadora", 0x194 => "Meu computador",
        0x221 => "Pesquisar", 0x223 => "Página inicial do navegador", 0x224 => "Navegador: voltar",
        0x225 => "Navegador: avançar", 0x226 => "Navegador: parar", 0x227 => "Navegador: atualizar", 0x22A => "Favoritos",
        _ => $"Mídia {usage:X}",
    };

    /// <summary>Consumer usages offered by the vendor app.</summary>
    public static readonly ushort[] ConsumerUsages =
        [0xCD, 0xB5, 0xB6, 0xB7, 0xE2, 0xE9, 0xEA, 0x183, 0x18A, 0x192, 0x194, 0x221, 0x223, 0x224, 0x225, 0x226, 0x227, 0x22A];

    private static Dictionary<int, (ushort, string)> Build()
    {
        var d = new Dictionary<int, (ushort, string)>();
        for (var i = 0; i < 26; i++) d[0x41 + i] = ((ushort)(0x04 + i), ((char)('A' + i)).ToString());
        for (var i = 1; i <= 9; i++) d[0x30 + i] = ((ushort)(0x1E + i - 1), i.ToString());
        d[0x30] = (0x27, "0");
        d[0x0D] = (0x28, "Enter"); d[0x1B] = (0x29, "Esc"); d[0x08] = (0x2A, "Backspace"); d[0x09] = (0x2B, "Tab");
        d[0x20] = (0x2C, "Espaço"); d[0xBD] = (0x2D, "-"); d[0xBB] = (0x2E, "="); d[0xDB] = (0x2F, "´");
        d[0xDD] = (0x30, "["); d[0xDC] = (0x31, "]"); d[0xBA] = (0x33, "Ç"); d[0xDE] = (0x34, "~");
        d[0xC0] = (0x35, "'"); d[0xBC] = (0x36, ","); d[0xBE] = (0x37, "."); d[0xBF] = (0x38, ";");
        d[0xC1] = (0x87, "/"); d[0xE2] = (0x64, "\\");
        d[0x14] = (0x39, "Caps Lock");
        for (var i = 0; i < 12; i++) d[0x70 + i] = ((ushort)(0x3A + i), $"F{i + 1}");
        d[0x2C] = (0x46, "Print Screen"); d[0x91] = (0x47, "Scroll Lock"); d[0x13] = (0x48, "Pause");
        d[0x2D] = (0x49, "Insert"); d[0x24] = (0x4A, "Home"); d[0x21] = (0x4B, "Page Up"); d[0x2E] = (0x4C, "Delete");
        d[0x23] = (0x4D, "End"); d[0x22] = (0x4E, "Page Down");
        d[0x27] = (0x4F, "→"); d[0x25] = (0x50, "←"); d[0x28] = (0x51, "↓"); d[0x26] = (0x52, "↑");
        d[0x90] = (0x53, "Num Lock"); d[0x6F] = (0x54, "Num /"); d[0x6A] = (0x55, "Num *"); d[0x6D] = (0x56, "Num -");
        d[0x6B] = (0x57, "Num +"); d[0x6E] = (0x63, "Num ,");
        for (var i = 1; i <= 9; i++) d[0x60 + i] = ((ushort)(0x59 + i - 1), $"Num {i}");
        d[0x60] = (0x62, "Num 0");
        d[0x5D] = (0x65, "Menu");
        return d;
    }
}
