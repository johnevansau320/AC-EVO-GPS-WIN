using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.Tests;

public class RoadRulesTests
{
    static Dictionary<string, string> T(params string[] kv)
    {
        var d = new Dictionary<string, string>();
        for (int i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
        return d;
    }

    [Theory]
    [InlineData("motorway", 130, 3, 2, 11f)]
    [InlineData("trunk", 100, 2, 1, 9f)]
    [InlineData("primary", 100, 2, 1, 7.5f)]
    [InlineData("secondary", 80, 1, 1, 7f)]
    [InlineData("tertiary", 70, 1, 0, 6.5f)]
    [InlineData("unclassified", 60, 0, 0, 5.5f)]
    [InlineData("residential", 50, 0, 0, 5.5f)]
    [InlineData("living_street", 10, 0, 0, 4.5f)]
    [InlineData("service", 20, 0, 0, 4f)]
    [InlineData("primary_link", 80, 2, 1, 5f)]
    [InlineData("tertiary_link", 50, 1, 0, 5f)]
    [InlineData("motorway_link", 110, 3, 2, 5f)]
    public void Classifies_highway_table(string highway, int speed, int grade, int cls, float width)
    {
        var a = RoadRules.Classify(T("highway", highway))!;

        Assert.Equal(speed, a.SpeedKmh);
        Assert.Equal(grade, a.Grade);
        Assert.Equal(cls, a.Cls);
        Assert.Equal(width, a.WidthM);
        Assert.False(a.SpeedTagged);
    }

    [Theory]
    [InlineData("highway", "footway")]
    [InlineData("highway", "cycleway")]
    [InlineData("highway", "track")]
    [InlineData("highway", "raceway")]
    [InlineData("building", "yes")]
    public void Drops_non_roads(string k, string v) => Assert.Null(RoadRules.Classify(T(k, v)));

    [Fact]
    public void Drops_private_and_driveways()
    {
        Assert.Null(RoadRules.Classify(T("highway", "residential", "access", "private")));
        Assert.Null(RoadRules.Classify(T("highway", "residential", "motor_vehicle", "no")));
        Assert.Null(RoadRules.Classify(T("highway", "service", "service", "driveway")));
        Assert.Null(RoadRules.Classify(T("highway", "service", "service", "parking_aisle")));
        Assert.Null(RoadRules.Classify(T("highway", "service", "service", "drive-through")));
    }

    [Fact]
    public void Access_private_but_motor_vehicle_destination_is_kept()
    {
        Assert.NotNull(RoadRules.Classify(T("highway", "residential", "access", "private", "motor_vehicle", "destination")));
        Assert.NotNull(RoadRules.Classify(T("highway", "residential", "access", "no", "motorcar", "yes")));
        Assert.Null(RoadRules.Classify(T("highway", "residential", "motor_vehicle", "yes", "motorcar", "no")));
        Assert.Null(RoadRules.Classify(T("highway", "unclassified", "access", "no", "motor_vehicle", "agricultural")));
        Assert.Null(RoadRules.Classify(T("highway", "unclassified", "motor_vehicle", "agricultural;forestry")));
        Assert.NotNull(RoadRules.Classify(T("highway", "unclassified", "access", "agricultural", "motorcar", "yes")));
    }

    [Fact]
    public void Tiny_tagged_speeds_are_clamped_and_motorway_links_are_one_way()
    {
        Assert.Equal(5, RoadRules.Classify(T("highway", "residential", "maxspeed", "2"))!.SpeedKmh);
        Assert.Equal(Oneway.Forward, RoadRules.Classify(T("highway", "motorway_link"))!.Oneway);
        Assert.Equal(Oneway.Both, RoadRules.Classify(T("highway", "motorway_link", "oneway", "no"))!.Oneway);
    }

    [Fact]
    public void Oneway_variants()
    {
        Assert.Equal(Oneway.Both, RoadRules.Classify(T("highway", "residential"))!.Oneway);
        Assert.Equal(Oneway.Forward, RoadRules.Classify(T("highway", "residential", "oneway", "yes"))!.Oneway);
        Assert.Equal(Oneway.Backward, RoadRules.Classify(T("highway", "residential", "oneway", "-1"))!.Oneway);
        var rb = RoadRules.Classify(T("highway", "primary", "junction", "roundabout"))!;
        Assert.Equal(Oneway.Forward, rb.Oneway);
        Assert.True(rb.IsRoundabout);
        Assert.Equal(Oneway.Both, RoadRules.Classify(T("highway", "primary", "junction", "roundabout", "oneway", "no"))!.Oneway);
        Assert.Equal(Oneway.Forward, RoadRules.Classify(T("highway", "motorway"))!.Oneway);
        Assert.True(RoadRules.Classify(T("highway", "primary", "junction", "circular"))!.IsRoundabout);
    }

    [Fact]
    public void Width_from_tag_then_lanes_then_table()
    {
        Assert.Equal(8.2f, RoadRules.Classify(T("highway", "primary", "width", "8.2", "lanes", "4"))!.WidthM);
        Assert.Equal(13f, RoadRules.Classify(T("highway", "primary", "lanes", "4"))!.WidthM);
        Assert.Equal(7.5f, RoadRules.Classify(T("highway", "primary", "width", "wide"))!.WidthM);
    }

    [Fact]
    public void Tagged_maxspeed_overrides_and_flags()
    {
        var a = RoadRules.Classify(T("highway", "secondary", "maxspeed", "70", "name", "Hauptstraße", "ref", "B 257"))!;

        Assert.Equal(70, a.SpeedKmh);
        Assert.True(a.SpeedTagged);
        Assert.Equal("Hauptstraße", a.Name);
        Assert.Equal("B 257", a.Ref);
        Assert.False(RoadRules.Classify(T("highway", "secondary", "maxspeed", "signals"))!.SpeedTagged);
    }

    [Fact]
    public void IsRaceway_only_for_raceway()
    {
        Assert.True(RoadRules.IsRaceway(T("highway", "raceway")));
        Assert.False(RoadRules.IsRaceway(T("highway", "primary")));
    }

    [Theory]
    [InlineData("50", 50)]
    [InlineData("DE:urban", 50)]
    [InlineData("DE:rural", 100)]
    [InlineData("DE:motorway", null)]
    [InlineData("none", null)]
    [InlineData("30 mph", 48)]
    [InlineData("50;30", 30)]
    [InlineData("signals", null)]
    [InlineData("walk", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Maxspeed_parsing(string? value, int? expected) => Assert.Equal(expected, RoadRules.ParseMaxspeed(value));
}
