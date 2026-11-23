using Fortrek.Core.Model;
using Fortrek.Core.Protocol;

namespace Fortrek.Core.Tests;

public class ChecksumTests
{
    [Fact]
    public void Pair_is_0x55_minus_value()
    {
        Assert.Equal(0x54, CompxChecksum.Pair(0x01));
        Assert.Equal(0xD5, CompxChecksum.Pair(0x80));
        Assert.Equal(0x55, CompxChecksum.Pair(0x00));
    }

    [Fact]
    public void ReadOnline_packet_layout()
    {
        // 0x55 - (0x08 + 0x03) = 0x4A
        var p = CompxDevice.BuildPacket(CompxCommand.ReadOnline, 0, 0, ReadOnlySpan<byte>.Empty);
        Assert.Equal("080300000000000000000000000000004A", Convert.ToHexString(p));
    }

    [Fact]
    public void ReadFlash_packet_carries_address_and_length()
    {
        var p = CompxDevice.BuildPacket(CompxCommand.ReadFlash, 0x010C, 10, ReadOnlySpan<byte>.Empty);
        Assert.Equal(0x08, p[0]);
        Assert.Equal(0x08, p[1]);
        Assert.Equal(0x01, p[3]);
        Assert.Equal(0x0C, p[4]);
        Assert.Equal(10, p[5]);
        Assert.Equal(CompxChecksum.Compute(p, 0, 16), p[16]);
    }
}

public class DpiCodecTests
{
    private readonly DpiCodec _codec = new();

    [Theory]
    [InlineData(400, 0x09, 0x00)]
    [InlineData(450, 0x0A, 0x00)]   // verified by a real write on the mouse
    [InlineData(800, 0x12, 0x00)]
    [InlineData(12000, 0x8D, 0x22)]
    [InlineData(24000, 0x8D, 0x33)]
    public void Encode_matches_values_seen_in_flash(int dpi, byte raw, byte flags)
    {
        var (x, y, f) = _codec.Encode(dpi);
        Assert.Equal(raw, x);
        Assert.Equal(raw, y);
        Assert.Equal(flags, f);
    }

    [Fact]
    public void Every_supported_value_round_trips()
    {
        foreach (var dpi in _codec.AllValues())
        {
            var (x, _, f) = _codec.Encode(dpi);
            Assert.Equal(dpi, _codec.Decode(x, f));
        }
    }

    [Theory]
    [InlineData(10, 50)]
    [InlineData(424, 400)]
    [InlineData(426, 450)]
    [InlineData(10130, 10100)]
    [InlineData(20090, 20000)]
    [InlineData(99999, 24000)]
    public void Snap_rounds_to_the_segment_step(int input, int expected) =>
        Assert.Equal(expected, _codec.Snap(input));
}

public class FlashLayoutTests
{
    private static readonly byte[] Dump = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Data", "flash_dump.bin"));
    private readonly DpiCodec _codec = new();

    [Fact]
    public void Decodes_the_real_dump()
    {
        var s = FlashLayout.Decode(Dump, _codec);
        Assert.Equal(ReportRate.Hz1000, s.ReportRate);
        Assert.Equal(7, s.DpiStageCount);
        Assert.Equal(2, s.CurrentDpiStage);
        Assert.Equal([400, 800, 1600, 3200, 6400, 12000, 24000, 24000], s.Dpi);
        Assert.Equal(new RgbColor(0xFF, 0, 0), s.DpiColors[0]);
        Assert.Equal(ButtonAction.Left, s.Buttons[0]);
        Assert.Equal(ButtonAction.DpiLoop, s.Buttons[5]);
        Assert.Equal(8, s.DebounceMs);
        Assert.Equal(6, s.SleepTime);
        Assert.Equal(new RgbColor(0xFF, 0, 0xFF), s.LightColor);
    }

    [Fact]
    public void Round_trip_writes_nothing()
    {
        var s = FlashLayout.Decode(Dump, _codec);
        var img = FlashLayout.Encode(s, _codec, Dump);
        Assert.Empty(FlashLayout.ChangedGroups(Dump, img));
        Assert.Equal(Dump.AsSpan(0, FlashLayout.ImageSize).ToArray(), img);
    }

    [Fact]
    public void Changing_one_dpi_touches_only_that_group()
    {
        var s = FlashLayout.Decode(Dump, _codec);
        s.Dpi[1] = 900;
        var img = FlashLayout.Encode(s, _codec, Dump);
        Assert.Equal([(0x10, 4)], FlashLayout.ChangedGroups(Dump, img));
    }

    [Fact]
    public void Unknown_region_is_never_written()
    {
        var s = FlashLayout.Decode(Dump, _codec);
        s.LightMode = 0;
        s.Buttons[3] = ButtonAction.Disabled;
        var img = FlashLayout.Encode(s, _codec, Dump);
        Assert.Equal(Dump.AsSpan(0x58, 8).ToArray(), img.AsSpan(0x58, 8).ToArray());
        Assert.DoesNotContain(FlashLayout.ChangedGroups(Dump, img), g => g.Address is >= 0x58 and < 0x60);
    }

    [Fact]
    public void Every_group_checksum_is_valid_after_encode()
    {
        var img = FlashLayout.Encode(new MouseSettings(), _codec);
        foreach (var (a, len) in FlashLayout.Groups)
        {
            if (len == 2) Assert.Equal(CompxChecksum.Pair(img[a]), img[a + 1]);
            else Assert.Equal(CompxChecksum.Compute(img, a, a + len - 1), img[a + len - 1]);
        }
    }
}
