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

/// <summary>Function assigned to a physical button: 3 bytes (type, p1, p2) stored at 0x60 + 4*i.</summary>
public record struct ButtonAction(byte Type, byte P1, byte P2)
{
    public static readonly ButtonAction Unassigned = new(0x00, 0, 0);
    public static readonly ButtonAction Disabled = new(0x07, 0, 0);
    public static readonly ButtonAction LightToggle = new(0x09, 0, 0);
    public static readonly ButtonAction Left = new(0x01, 0x01, 0);
    public static readonly ButtonAction Right = new(0x01, 0x02, 0);
    public static readonly ButtonAction Middle = new(0x01, 0x04, 0);
    public static readonly ButtonAction Back = new(0x01, 0x08, 0);
    public static readonly ButtonAction Forward = new(0x01, 0x10, 0);
    public static readonly ButtonAction DpiLoop = new(0x02, 0x01, 0);
    public static readonly ButtonAction DpiUp = new(0x02, 0x02, 0);
    public static readonly ButtonAction DpiDown = new(0x02, 0x03, 0);

    public static ButtonAction Media(ushort consumerUsage) => new(0x0A, (byte)consumerUsage, (byte)(consumerUsage >> 8));
    public static ButtonAction FireKey(byte intervalOrSpeed, byte count) => new(0x04, intervalOrSpeed, count);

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

    // Lighting (0x4C..0x57). Modes: 0 off, 1 rainbow wave, 2 single-color breathing, 3 solid rainbow, 4 neon, 5 rainbow blink, 6 colorful
    public byte LightMode { get; set; } = 2;
    public byte LightBrightness { get; set; } = 0x80;
    public byte LightSpeed { get; set; } = 3;
    public byte LightOption { get; set; }
    public RgbColor LightColor { get; set; } = new(0xFF, 0x00, 0xFF);

    // DPI light effect (0xA0..0xA6): mode (0 off, 1 steady, 2 breathing), RGB, speed?, brightness?
    public byte DpiLightMode { get; set; } = 1;
    public RgbColor DpiLightColor { get; set; } = new(0xFF, 0xFF, 0xFF);
    public byte DpiLightParamA { get; set; } = 8;
    public byte DpiLightParamB { get; set; } = 9;
    public bool DpiLightEnabled { get; set; } = true;

    // Performance / power (0xA9..0xBB)
    public byte DebounceMs { get; set; } = 8;
    public bool MotionSync { get; set; } = true;
    /// <summary>Sleep timeout in units of 10 s.</summary>
    public byte SleepTime { get; set; } = 6;
    public bool AngleSnap { get; set; }
    public bool RippleControl { get; set; }
    public byte UnknownB3 { get; set; }
    public byte UnknownB5 { get; set; }
    /// <summary>Lights-off-when-idle timeout in units of 10 s.</summary>
    public byte LightOffTime { get; set; } = 6;
    public byte UnknownB9 { get; set; }
    public byte UnknownBB { get; set; }
    public byte Unknown06 { get; set; }
    public byte Unknown08 { get; set; }

    public ButtonAction[] Buttons { get; set; } = new ButtonAction[ButtonSlots];

    public MouseSettings Clone()
    {
        var c = (MouseSettings)MemberwiseClone();
        c.Dpi = (int[])Dpi.Clone();
        c.DpiColors = (RgbColor[])DpiColors.Clone();
        c.Buttons = (ButtonAction[])Buttons.Clone();
        return c;
    }
}
