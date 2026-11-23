using System.Reflection;
using System.Text.RegularExpressions;

namespace Fortrek.Core.Protocol;

/// <summary>
/// Converts DPI values to the 3 flash bytes [raw, raw, flags] and back, replicating the
/// original driver: DPI ranges are split into segments; higher segments use a x2/x4
/// multiplier flag and the sensor register value comes from driver_sensor.h.
/// </summary>
public sealed partial class DpiCodec
{
    public sealed record Segment(int Min, int Max, int Step);

    /// <summary>From Config.ini: DPIRange=50,10000,50,10100,12000,100,12100,20000,100,20200,24000,200,0x33</summary>
    public static readonly IReadOnlyList<Segment> DefaultSegments =
    [
        new(50, 10000, 50),
        new(10100, 12000, 100),
        new(12100, 20000, 100),
        new(20200, 24000, 200),
    ];

    private readonly Dictionary<int, byte> _dpiToRaw;
    private readonly Dictionary<byte, int> _rawToDpi;

    public string Sensor { get; }
    public IReadOnlyList<Segment> Segments { get; }
    public int MinDpi => Segments[0].Min;
    public int MaxDpi => Segments[^1].Max;

    public DpiCodec(string sensor = "3311", IReadOnlyList<Segment>? segments = null)
    {
        Sensor = sensor;
        Segments = segments ?? DefaultSegments;
        _dpiToRaw = LoadSensorTable(sensor);
        _rawToDpi = new();
        foreach (var (dpi, raw) in _dpiToRaw.OrderBy(kv => kv.Key))
            _rawToDpi.TryAdd(raw, dpi);
    }

    /// <summary>Rounds an arbitrary DPI to the nearest value the mouse accepts.</summary>
    public int Snap(int dpi)
    {
        dpi = Math.Clamp(dpi, MinDpi, MaxDpi);
        var best = Segments[0].Min;
        foreach (var s in Segments)
        {
            var v = Math.Clamp(s.Min + (int)Math.Round((dpi - s.Min) / (double)s.Step) * s.Step, s.Min, s.Max);
            if (Math.Abs(v - dpi) < Math.Abs(best - dpi)) best = v;
        }
        return best;
    }

    public IEnumerable<int> AllValues() =>
        Segments.SelectMany(s => Enumerable.Range(0, (s.Max - s.Min) / s.Step + 1).Select(i => s.Min + i * s.Step));

    public (byte X, byte Y, byte Flags) Encode(int dpi)
    {
        dpi = Snap(dpi);
        var (flags, mult) = SegmentFlags(dpi);
        var baseDpi = dpi / mult;
        int raw;
        if (_dpiToRaw.TryGetValue(baseDpi, out var tableRaw))
        {
            raw = tableRaw;
        }
        else
        {
            raw = baseDpi / 50 - 1;
            if (Sensor is "3395" or "3950")
            {
                var hi = raw >> 8;
                flags |= (byte)(((hi << 4) | hi) << 2);
            }
        }
        return ((byte)raw, (byte)raw, flags);
    }

    public int Decode(byte raw, byte flags)
    {
        var mult = (flags & 0x33) switch
        {
            0x33 => 4,
            0x22 or 0x11 => 2,
            _ => 1,
        };
        int baseDpi;
        if (_rawToDpi.TryGetValue(raw, out var dpi))
        {
            baseDpi = dpi;
        }
        else
        {
            var hi = (flags >> 2) & 0x3;
            baseDpi = ((hi << 8 | raw) + 1) * 50;
        }
        return baseDpi * mult;
    }

    /// <summary>Segment index 0 → (0,x1); 1 → (0x22,x2); 2 → (0x11,x2); 3 → (0x33,x4).</summary>
    private (byte Flags, int Mult) SegmentFlags(int dpi)
    {
        var idx = 0;
        for (var i = Segments.Count - 1; i >= 0; i--)
        {
            if (Segments[i].Min <= dpi) { idx = i; break; }
        }
        return idx switch
        {
            3 => (0x33, 4),
            2 => (0x11, 2),
            1 => (0x22, 2),
            _ => (0x00, 1),
        };
    }

    [GeneratedRegex(@"#define\s+SENSOR_(\w+?)_DPI_(\d+)\s+0x([0-9A-Fa-f]+)")]
    private static partial Regex DefineRegex();

    private static Dictionary<int, byte> LoadSensorTable(string sensor)
    {
        var map = new Dictionary<int, byte>();
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Fortrek.Core.Resources.driver_sensor.h");
        if (s is null) return map;
        using var r = new StreamReader(s);
        foreach (Match m in DefineRegex().Matches(r.ReadToEnd()))
        {
            if (m.Groups[1].Value != sensor) continue;
            map[int.Parse(m.Groups[2].Value)] = Convert.ToByte(m.Groups[3].Value, 16);
        }
        return map;
    }
}
