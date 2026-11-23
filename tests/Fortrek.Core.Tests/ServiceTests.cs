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
        s.Buttons[4] = ButtonAction.Media(0xE9);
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
        Assert.Equal(ButtonAction.Media(0xE9), p.Settings.Buttons[4]);
        Assert.Contains("\"#010203\"", json);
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
