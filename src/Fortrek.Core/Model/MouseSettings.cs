namespace Fortrek.Core.Model;

public enum ReportRate : byte
{
    Hz125 = 0x08,
    Hz250 = 0x04,
    Hz500 = 0x02,
    Hz1000 = 0x01,
    Hz2000 = 0x10,
    Hz4000 = 0x20,
    Hz8000 = 0x40,
}

public static class ReportRateExtensions
{
    public static int ToHz(this ReportRate r) => r switch
    {
        ReportRate.Hz125 => 125,
        ReportRate.Hz250 => 250,
        ReportRate.Hz500 => 500,
        ReportRate.Hz1000 => 1000,
        ReportRate.Hz2000 => 2000,
        ReportRate.Hz4000 => 4000,
        ReportRate.Hz8000 => 8000,
        _ => 0,
    };

    public static readonly ReportRate[] All =
        [ReportRate.Hz125, ReportRate.Hz250, ReportRate.Hz500, ReportRate.Hz1000, ReportRate.Hz2000, ReportRate.Hz4000, ReportRate.Hz8000];
}

public record struct RgbColor(byte R, byte G, byte B)
{
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    public static RgbColor Parse(string hex)
    {
        hex = hex.TrimStart('#');
        return new RgbColor(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
    }
}

/// <summary>
/// Function assigned to a button: 3 bytes (type, p1, p2) stored at 0x60 + 4*i.
/// Types from the vendor app's SetKeyFunction call sites: 0 disable, 1 mouse button, 2 DPI, 3 horizontal scroll,
/// 5 key combo/media (table entry with the same index), 6 macro (p1 = record index, p2 = repeat), 7 polling-rate switch,
/// 8 lighting toggle, 9 profile switch, 0x0A DPI lock, 0x0B vertical scroll.
/// </summary>
public record struct ButtonAction(byte Type, byte P1, byte P2)
{
    public const byte TypeCombo = 0x05, TypeMacro = 0x06;

    public static readonly ButtonAction Disabled = new(0x00, 0, 0);
    public static readonly ButtonAction Left = new(0x01, 0x01, 0);
    public static readonly ButtonAction Right = new(0x01, 0x02, 0);
    public static readonly ButtonAction Middle = new(0x01, 0x04, 0);
    public static readonly ButtonAction Back = new(0x01, 0x08, 0);
    public static readonly ButtonAction Forward = new(0x01, 0x10, 0);
    public static readonly ButtonAction DpiLoop = new(0x02, 0x01, 0);
    public static readonly ButtonAction DpiUp = new(0x02, 0x02, 0);
    public static readonly ButtonAction DpiDown = new(0x02, 0x03, 0);
    public static readonly ButtonAction ScrollLeft = new(0x03, 0x01, 0);
    public static readonly ButtonAction ScrollRight = new(0x03, 0x02, 0);
    public static readonly ButtonAction Combo = new(TypeCombo, 0, 0);
    public static readonly ButtonAction RateSwitch = new(0x07, 0, 0);
    public static readonly ButtonAction LightToggleAll = new(0x08, 0, 0);
    public static readonly ButtonAction LightToggleDpi = new(0x08, 1, 0);
    public static readonly ButtonAction LightToggleLogo = new(0x08, 3, 0);
    public static readonly ButtonAction LightToggleStrip = new(0x08, 4, 0);
    public static readonly ButtonAction ProfileSwitch = new(0x09, 0, 0);
    public static readonly ButtonAction ScrollUp = new(0x0B, 0x01, 0);
    public static readonly ButtonAction ScrollDown = new(0x0B, 0x02, 0);

    /// <summary>Macro stored in the record with the same index as the button; repeat 1..250 times.</summary>
    public static ButtonAction Macro(int slot, byte repeat) => new(TypeMacro, (byte)slot, Math.Clamp(repeat, (byte)1, (byte)250));

    public bool IsCombo => Type == TypeCombo;
    public bool IsMacro => Type == TypeMacro;

    public override string ToString() => $"{Type:X2}-{P1:X2}-{P2:X2}";
}

/// <summary>Complete, editable view of the mouse configuration flash.</summary>
public sealed class MouseSettings
{
    public const int DpiSlots = 8;
    public const int ButtonSlots = 16;

    public ReportRate ReportRate { get; set; } = ReportRate.Hz1000;
    public int DpiStageCount { get; set; } = 6;
    public int CurrentDpiStage { get; set; } = 2;
    /// <summary>Lift-off distance option: 1, 2 or 3 (driver shows them as 1 mm / 2 mm / 0.7 mm).</summary>
    public byte LiftOffDistance { get; set; } = 1;
    public int[] Dpi { get; set; } = [400, 800, 1600, 3200, 6400, 12000, 24000, 24000];
    public RgbColor[] DpiColors { get; set; } = new RgbColor[DpiSlots];

    // Main lighting (0xA0..0xA6 group + on/off pair at 0xA7), per FunctionSet::SetLight* in the vendor app.
    /// <summary>Light on/off (0xA7). When off the mode byte is kept as is.</summary>
    public bool LightOn { get; set; } = true;
    /// <summary>1 rainbow stream, 2 single-color breathing, 3 solid rainbow, 4 neon, 5 rainbow flashing, 6 colorful.</summary>
    public byte LightMode { get; set; } = 1;
    public RgbColor LightColor { get; set; } = new(0xFF, 0x00, 0xFF);
    /// <summary>0..9 (UI 1..10).</summary>
    public byte LightSpeed { get; set; } = 7;
    /// <summary>0..9 (UI 1..10).</summary>
    public byte LightBrightness { get; set; } = 9;
    /// <summary>Turn the lights off while the mouse is moving (0xB3).</summary>
    public bool LightOffWhileMoving { get; set; }

    // DPI indicator effect (0x4C..0x53).
    public bool DpiLightOn { get; set; }
    /// <summary>1 steady, 2 breathing.</summary>
    public byte DpiLightMode { get; set; } = 2;
    /// <summary>Raw brightness, one of <see cref="DpiBrightnessSteps"/>.</summary>
    public byte DpiLightBrightness { get; set; } = 128;
    /// <summary>1..5.</summary>
    public byte DpiLightSpeed { get; set; } = 3;
    /// <summary>Vendor brightness slider steps 1..10 → raw value.</summary>
    public static readonly byte[] DpiBrightnessSteps = [16, 30, 60, 90, 128, 150, 180, 210, 230, 255];

    // Performance / power (0xA9..0xB9)
    public byte DebounceMs { get; set; } = 8;
    public bool MotionSync { get; set; } = true;
    /// <summary>Mouse sleep / lights-off idle time in units of 10 s (0xAD).</summary>
    public byte SleepTime { get; set; } = 6;
    public bool AngleSnap { get; set; }
    public bool RippleControl { get; set; }
    /// <summary>High-performance mode switch (0xB5).</summary>
    public bool HighPerformance { get; set; }
    /// <summary>High-performance mode duration in units of 10 s (0xB7).</summary>
    public byte HighPerformanceTime { get; set; } = 6;
    /// <summary>Sensor mode (0xB9), raw 0..2.</summary>
    public byte SensorMode { get; set; }
    public byte Unknown06 { get; set; }
    public byte Unknown08 { get; set; }

    public ButtonAction[] Buttons { get; set; } = new ButtonAction[ButtonSlots];
    /// <summary>Key combo per button slot (used when the slot's type is 5).</summary>
    public KeyCombo?[] Combos { get; set; } = new KeyCombo?[ButtonSlots];
    /// <summary>Macro per button slot (used when the slot's type is 6).</summary>
    public MacroRecord?[] Macros { get; set; } = new MacroRecord?[ButtonSlots];

    public MouseSettings Clone()
    {
        var c = (MouseSettings)MemberwiseClone();
        c.Dpi = (int[])Dpi.Clone();
        c.DpiColors = (RgbColor[])DpiColors.Clone();
        c.Buttons = (ButtonAction[])Buttons.Clone();
        c.Combos = Combos.Select(k => k is null ? null : new KeyCombo(k.Keys)).ToArray();
        c.Macros = Macros.Select(m => m?.Clone()).ToArray();
        return c;
    }
}
