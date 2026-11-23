using System.Text.Json;
using Fortrek.Core.Model;
using Fortrek.Core.Services;

namespace Fortrek.Core.Tests;

public class ChargeEstimatorTests
{
    private static readonly DateTime T0 = new(2026, 11, 23, 10, 0, 0);

    [Fact]
    public void Not_charging_has_no_estimate()
    {
        var e = new ChargeEstimator();
        e.AddSample(T0, 50, charging: false);
        Assert.Null(e.Remaining);
    }

    [Fact]
    public void Uses_learned_rate_until_enough_data()
    {
        var e = new ChargeEstimator { LearnedRate = 1.0 };
        e.AddSample(T0, 50, true);
        Assert.False(e.IsMeasured);
        // 40 points at 1%/min + 10 points at half speed
        Assert.Equal(TimeSpan.FromMinutes(40 + 20), e.Remaining);
    }

    [Fact]
    public void Switches_to_measured_rate()
    {
        var e = new ChargeEstimator { LearnedRate = 1.0 };
        e.AddSample(T0, 20, true);
        e.AddSample(T0.AddMinutes(10), 25, true); // 0.5 %/min
        Assert.True(e.IsMeasured);
        Assert.Equal(0.5, e.MeasuredRate!.Value, 3);
        Assert.Equal(TimeSpan.FromMinutes(65 / 0.5 + 10 / 0.25), e.Remaining);
    }

    [Fact]
    public void Full_battery_needs_no_time() =>
        Assert.Equal(TimeSpan.Zero, ChargeEstimator.Estimate(100, 1));

    [Fact]
    public void Learns_speed_when_charging_stops()
    {
        var e = new ChargeEstimator { LearnedRate = 1.0 };
        e.AddSample(T0, 20, true);
        e.AddSample(T0.AddMinutes(10), 25, true);
        e.AddSample(T0.AddMinutes(11), 25, false);
        Assert.Equal(0.75, e.LearnedRate, 3);
        Assert.Null(e.Remaining);
    }

    [Fact]
    public void Ignores_dip_after_plugging_in()
    {
        var e = new ChargeEstimator();
        e.AddSample(T0, 30, true);
        e.AddSample(T0.AddMinutes(1), 29, true);
        e.AddSample(T0.AddMinutes(6), 34, true);
        Assert.Equal(4 / 6.0, e.MeasuredRate!.Value, 3);
    }
}

public class ProfileStoreTests
{
    [Fact]
    public void Profile_document_round_trips_through_json()
    {
        var s = new MouseSettings { ReportRate = ReportRate.Hz2000, LightColor = new RgbColor(1, 2, 3) };
        s.Buttons[4] = ButtonAction.Combo;
        s.Combos[4] = new KeyCombo([new(KeyKind.Consumer, 0xE9)]);
        s.Buttons[5] = ButtonAction.Macro(5, 3);
        s.Macros[5] = new MacroRecord { Name = "M", Events = [new(true, KeyKind.Key, 4, 10), new(false, KeyKind.Key, 4, 0)] };
        var doc = new ProfileDocument();
        doc.Profiles.Add(new Profile { Name = "CS2", Apps = ["cs2.exe"], Settings = s });

        var json = JsonSerializer.Serialize(doc, ProfileStore.Json);
        var path = Path.GetTempFileName();
        File.WriteAllText(path, json);
        var back = ProfileStore.Import(path);
        File.Delete(path);

        var p = Assert.Single(back.Profiles);
        Assert.Equal("CS2", p.Name);
        Assert.Equal(["cs2.exe"], p.Apps);
        Assert.Equal(ReportRate.Hz2000, p.Settings!.ReportRate);
        Assert.Equal(new RgbColor(1, 2, 3), p.Settings.LightColor);
        Assert.Equal(ButtonAction.Combo, p.Settings.Buttons[4]);
        Assert.Equal(new KeyCombo([new(KeyKind.Consumer, 0xE9)]), p.Settings.Combos[4]);
        Assert.Equal(s.Macros[5], p.Settings.Macros[5]);
        Assert.Contains("\"#010203\"", json);
    }

    [Fact]
    public void Version_1_lighting_fields_move_to_their_real_names()
    {
        const string v1 = """
        {"version":1,"profiles":[{"name":"P","settings":{"lightMode":2,"lightBrightness":128,"lightSpeed":3,"lightOption":0,
         "lightColor":"#FF00FF","dpiLightMode":4,"dpiLightColor":"#00FF00","dpiLightParamA":7,"dpiLightParamB":9,
         "dpiLightEnabled":true,"lightOffTime":12,"unknownB5":1}}]}
        """;
        var s = ProfileStore.Parse(v1).Profiles[0].Settings!;
        Assert.Equal(4, s.LightMode);
        Assert.Equal(new RgbColor(0, 0xFF, 0), s.LightColor);
        Assert.Equal(7, s.LightSpeed);
        Assert.Equal(9, s.LightBrightness);
        Assert.True(s.LightOn);
        Assert.Equal(2, s.DpiLightMode);
        Assert.Equal(128, s.DpiLightBrightness);
        Assert.False(s.DpiLightOn);
        Assert.Equal(12, s.HighPerformanceTime);
        Assert.True(s.HighPerformance);
    }

    [Fact]
    public void Empty_document_gets_a_default_profile()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "{}");
        var doc = ProfileStore.Import(path);
        File.Delete(path);
        Assert.Single(doc.Profiles);
        Assert.Equal(doc.Profiles[0].Name, doc.Options.DefaultProfile);
    }
}
