using Avalonia.Input;

namespace Fortrek.App.Infrastructure;

/// <summary>
/// Converts Avalonia key events to the Windows virtual-key codes used by <see cref="Fortrek.Core.Model.KeyNames"/>.
/// The physical key (scan position) is preferred, so the HID usage sent by the mouse matches the key the user
/// pressed on any layout and any OS (the table follows the US positions, which is what Windows reports).
/// </summary>
public static class KeyMapping
{
    public static int ToVirtualKey(KeyEventArgs e)
    {
        var vk = FromPhysical(e.PhysicalKey);
        return vk != 0 ? vk : FromKey(e.Key);
    }

    private static int FromPhysical(PhysicalKey k) => k switch
    {
        >= PhysicalKey.A and <= PhysicalKey.Z => 0x41 + (k - PhysicalKey.A),
        >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => 0x30 + (k - PhysicalKey.Digit0),
        >= PhysicalKey.NumPad0 and <= PhysicalKey.NumPad9 => 0x60 + (k - PhysicalKey.NumPad0),
        >= PhysicalKey.F1 and <= PhysicalKey.F24 => 0x70 + (k - PhysicalKey.F1),
        PhysicalKey.Enter or PhysicalKey.NumPadEnter => 0x0D,
        PhysicalKey.Escape => 0x1B,
        PhysicalKey.Backspace => 0x08,
        PhysicalKey.Tab => 0x09,
        PhysicalKey.Space => 0x20,
        PhysicalKey.Minus => 0xBD,
        PhysicalKey.Equal => 0xBB,
        PhysicalKey.BracketLeft => 0xDB,
        PhysicalKey.BracketRight => 0xDD,
        PhysicalKey.Backslash => 0xDC,
        PhysicalKey.Semicolon => 0xBA,
        PhysicalKey.Quote => 0xDE,
        PhysicalKey.Backquote => 0xC0,
        PhysicalKey.Comma => 0xBC,
        PhysicalKey.Period => 0xBE,
        PhysicalKey.Slash => 0xBF,
        PhysicalKey.IntlRo => 0xC1,
        PhysicalKey.IntlBackslash => 0xE2,
        PhysicalKey.CapsLock => 0x14,
        PhysicalKey.PrintScreen => 0x2C,
        PhysicalKey.ScrollLock => 0x91,
        PhysicalKey.Pause => 0x13,
        PhysicalKey.Insert => 0x2D,
        PhysicalKey.Home => 0x24,
        PhysicalKey.PageUp => 0x21,
        PhysicalKey.Delete => 0x2E,
        PhysicalKey.End => 0x23,
        PhysicalKey.PageDown => 0x22,
        PhysicalKey.ArrowRight => 0x27,
        PhysicalKey.ArrowLeft => 0x25,
        PhysicalKey.ArrowDown => 0x28,
        PhysicalKey.ArrowUp => 0x26,
        PhysicalKey.NumLock => 0x90,
        PhysicalKey.NumPadDivide => 0x6F,
        PhysicalKey.NumPadMultiply => 0x6A,
        PhysicalKey.NumPadSubtract => 0x6D,
        PhysicalKey.NumPadAdd => 0x6B,
        PhysicalKey.NumPadDecimal or PhysicalKey.NumPadComma => 0x6E,
        PhysicalKey.ContextMenu => 0x5D,
        PhysicalKey.ControlLeft => 0xA2,
        PhysicalKey.ControlRight => 0xA3,
        PhysicalKey.ShiftLeft => 0xA0,
        PhysicalKey.ShiftRight => 0xA1,
        PhysicalKey.AltLeft => 0xA4,
        PhysicalKey.AltRight => 0xA5,
        PhysicalKey.MetaLeft => 0x5B,
        PhysicalKey.MetaRight => 0x5C,
        _ => 0,
    };

    private static int FromKey(Key k) => k switch
    {
        >= Key.A and <= Key.Z => 0x41 + (k - Key.A),
        >= Key.D0 and <= Key.D9 => 0x30 + (k - Key.D0),
        >= Key.NumPad0 and <= Key.NumPad9 => 0x60 + (k - Key.NumPad0),
        >= Key.F1 and <= Key.F24 => 0x70 + (k - Key.F1),
        Key.Enter => 0x0D,
        Key.Escape => 0x1B,
        Key.Back => 0x08,
        Key.Tab => 0x09,
        Key.Space => 0x20,
        Key.CapsLock => 0x14,
        Key.PrintScreen => 0x2C,
        Key.Scroll => 0x91,
        Key.Pause => 0x13,
        Key.Insert => 0x2D,
        Key.Home => 0x24,
        Key.PageUp => 0x21,
        Key.Delete => 0x2E,
        Key.End => 0x23,
        Key.PageDown => 0x22,
        Key.Right => 0x27,
        Key.Left => 0x25,
        Key.Down => 0x28,
        Key.Up => 0x26,
        Key.NumLock => 0x90,
        Key.Divide => 0x6F,
        Key.Multiply => 0x6A,
        Key.Subtract => 0x6D,
        Key.Add => 0x6B,
        Key.Decimal => 0x6E,
        Key.Apps => 0x5D,
        Key.LeftCtrl => 0xA2,
        Key.RightCtrl => 0xA3,
        Key.LeftShift => 0xA0,
        Key.RightShift => 0xA1,
        Key.LeftAlt => 0xA4,
        Key.RightAlt => 0xA5,
        Key.LWin => 0x5B,
        Key.RWin => 0x5C,
        _ => 0,
    };
}
