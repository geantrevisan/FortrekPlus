using Fortrek.Core.Model;

namespace Fortrek.Core.Protocol;

/// <summary>
/// Maps <see cref="MouseSettings"/> to the 0x00..0xBF configuration flash image and back.
/// Layout recovered from HIDUsb.dll (MouseConfigParser / ProtocolDataParser / ProtocolDataUpdate):
/// single values are stored as (v, 0x55-v) pairs; groups end with a 0x55-sum checksum byte.
/// </summary>
public static class FlashLayout
{
    public const int ImageSize = 0xC0;

    /// <summary>Independently writable groups (address, length). 0x54..0x5F and 0xBB are not vendor fields and are never written.</summary>
    public static readonly IReadOnlyList<(int Address, int Length)> Groups = BuildGroups();

    private static List<(int, int)> BuildGroups()
    {
        var g = new List<(int, int)>();
        for (var a = 0x00; a <= 0x0A; a += 2) g.Add((a, 2));
        for (var i = 0; i < 8; i++) g.Add((0x0C + 4 * i, 4));      // DPI values
        for (var i = 0; i < 8; i++) g.Add((0x2C + 4 * i, 4));      // DPI colors
        for (var a = 0x4C; a <= 0x52; a += 2) g.Add((a, 2));        // DPI indicator
        for (var i = 0; i < 16; i++) g.Add((0x60 + 4 * i, 4));     // buttons
        g.Add((0xA0, 7));                                           // main light
        for (var a = 0xA7; a <= 0xB9; a += 2) g.Add((a, 2));
        return g;
    }

    public static MouseSettings Decode(ReadOnlySpan<byte> img, DpiCodec codec)
    {
        var s = new MouseSettings();
        s.ReportRate = Enum.IsDefined((ReportRate)Pair(img, 0x00, 1)) ? (ReportRate)Pair(img, 0x00, 1) : ReportRate.Hz1000;
        s.DpiStageCount = Math.Clamp((int)Pair(img, 0x02, 6), 1, MouseSettings.DpiSlots);
        s.CurrentDpiStage = Pair(img, 0x04, 2) < s.DpiStageCount ? Pair(img, 0x04, 2) : 0;
        s.Unknown06 = Pair(img, 0x06, 0);
        s.Unknown08 = Pair(img, 0x08, 0);
        s.LiftOffDistance = Pair(img, 0x0A, 1);

        for (var i = 0; i < MouseSettings.DpiSlots; i++)
        {
            var a = 0x0C + 4 * i;
            s.Dpi[i] = GroupOk(img, a, 3) ? codec.Decode(img[a], img[a + 2]) : 800;
            var c = 0x2C + 4 * i;
            s.DpiColors[i] = GroupOk(img, c, 3) ? new RgbColor(img[c], img[c + 1], img[c + 2]) : new RgbColor(0xFF, 0xFF, 0xFF);
        }

        s.DpiLightMode = Pair(img, 0x4C, 2);
        s.DpiLightBrightness = Pair(img, 0x4E, 128);
        s.DpiLightSpeed = Pair(img, 0x50, 3);
        s.DpiLightOn = Pair(img, 0x52, 0) != 0;

        for (var i = 0; i < MouseSettings.ButtonSlots; i++)
        {
            var a = 0x60 + 4 * i;
            s.Buttons[i] = GroupOk(img, a, 3) ? new ButtonAction(img[a], img[a + 1], img[a + 2]) : ButtonAction.Disabled;
        }

        if (GroupOk(img, 0xA0, 6))
        {
            s.LightMode = img[0xA0] is >= 1 and <= 6 ? img[0xA0] : (byte)1;
            s.LightColor = new RgbColor(img[0xA1], img[0xA2], img[0xA3]);
            s.LightSpeed = Math.Min(img[0xA4], (byte)9);
            s.LightBrightness = Math.Min(img[0xA5], (byte)9);
        }
        s.LightOn = Pair(img, 0xA7, 1) != 0;
        s.DebounceMs = Pair(img, 0xA9, 8);
        s.MotionSync = Pair(img, 0xAB, 1) != 0;
        s.SleepTime = Pair(img, 0xAD, 6);
        s.AngleSnap = Pair(img, 0xAF, 0) != 0;
        s.RippleControl = Pair(img, 0xB1, 0) != 0;
        s.LightOffWhileMoving = Pair(img, 0xB3, 0) != 0;
        s.HighPerformance = Pair(img, 0xB5, 0) != 0;
        s.HighPerformanceTime = Pair(img, 0xB7, 6);
        s.SensorMode = Pair(img, 0xB9, 0);
        return s;
    }

    /// <summary>Builds a full image. Bytes of <paramref name="baseImage"/> outside known groups are preserved.</summary>
    public static byte[] Encode(MouseSettings s, DpiCodec codec, ReadOnlySpan<byte> baseImage = default)
    {
        var img = new byte[ImageSize];
        if (baseImage.Length >= ImageSize) baseImage[..ImageSize].CopyTo(img);
        else Array.Fill(img, (byte)0xFF);

        SetPair(img, 0x00, (byte)s.ReportRate);
        SetPair(img, 0x02, (byte)Math.Clamp(s.DpiStageCount, 1, MouseSettings.DpiSlots));
        SetPair(img, 0x04, (byte)Math.Clamp(s.CurrentDpiStage, 0, s.DpiStageCount - 1));
        SetPair(img, 0x06, s.Unknown06);
        SetPair(img, 0x08, s.Unknown08);
        SetPair(img, 0x0A, s.LiftOffDistance);

        for (var i = 0; i < MouseSettings.DpiSlots; i++)
        {
            var (x, y, f) = codec.Encode(s.Dpi[i]);
            SetGroup(img, 0x0C + 4 * i, x, y, f);
            var c = s.DpiColors[i];
            SetGroup(img, 0x2C + 4 * i, c.R, c.G, c.B);
        }

        SetPair(img, 0x4C, s.DpiLightMode);
        SetPair(img, 0x4E, s.DpiLightBrightness);
        SetPair(img, 0x50, s.DpiLightSpeed);
        SetPair(img, 0x52, (byte)(s.DpiLightOn ? 1 : 0));

        for (var i = 0; i < MouseSettings.ButtonSlots; i++)
        {
            var b = s.Buttons[i];
            SetGroup(img, 0x60 + 4 * i, b.Type, b.P1, b.P2);
        }

        SetGroup(img, 0xA0, s.LightMode, s.LightColor.R, s.LightColor.G, s.LightColor.B, s.LightSpeed, s.LightBrightness);
        SetPair(img, 0xA7, (byte)(s.LightOn ? 1 : 0));
        SetPair(img, 0xA9, s.DebounceMs);
        SetPair(img, 0xAB, (byte)(s.MotionSync ? 1 : 0));
        SetPair(img, 0xAD, s.SleepTime);
        SetPair(img, 0xAF, (byte)(s.AngleSnap ? 1 : 0));
        SetPair(img, 0xB1, (byte)(s.RippleControl ? 1 : 0));
        SetPair(img, 0xB3, (byte)(s.LightOffWhileMoving ? 1 : 0));
        SetPair(img, 0xB5, (byte)(s.HighPerformance ? 1 : 0));
        SetPair(img, 0xB7, s.HighPerformanceTime);
        SetPair(img, 0xB9, s.SensorMode);
        return img;
    }

    /// <summary>Groups whose bytes differ between two images.</summary>
    public static IEnumerable<(int Address, int Length)> ChangedGroups(ReadOnlySpan<byte> oldImg, ReadOnlySpan<byte> newImg)
    {
        var result = new List<(int, int)>();
        foreach (var (a, len) in Groups)
        {
            if (oldImg.Length < a + len || !oldImg.Slice(a, len).SequenceEqual(newImg.Slice(a, len)))
                result.Add((a, len));
        }
        return result;
    }

    private static byte Pair(ReadOnlySpan<byte> img, int a, byte fallback) =>
        img.Length > a + 1 && img[a + 1] == CompxChecksum.Pair(img[a]) ? img[a] : fallback;

    private static bool GroupOk(ReadOnlySpan<byte> img, int a, int dataLen) =>
        img.Length > a + dataLen && img[a + dataLen] == CompxChecksum.Compute(img, a, a + dataLen);

    private static void SetPair(byte[] img, int a, byte v)
    {
        img[a] = v;
        img[a + 1] = CompxChecksum.Pair(v);
    }

    private static void SetGroup(byte[] img, int a, params byte[] data)
    {
        data.CopyTo(img, a);
        img[a + data.Length] = CompxChecksum.Compute(img, a, a + data.Length);
    }
}
