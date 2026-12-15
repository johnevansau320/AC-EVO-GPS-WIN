namespace AcEvoGps.Tests;

public class EvoParserTests
{
    static BlockBuilder Phys() => new(EvoLayout.PhysicsSize);
    static BlockBuilder Gfx() => new(EvoLayout.GraphicsSize);
    static BlockBuilder Stat() => new(EvoLayout.StaticSize);

    [Fact]
    public void Parses_physics_fields()
    {
        var phys = Phys()
            .Int(0, 77)
            .Float(28, 123.5f)
            .Floats(32, 1, 2, 3)
            .Float(208, 1.25f)
            .Floats(420, 10, 1, 20, 12, 1, 20, 10, 1, 24, 12, 1, 24);

        var s = EvoParser.Parse(phys.Bytes, Gfx().Bytes, Stat().Bytes);

        Assert.Equal(77, s.PhysicsPacketId);
        Assert.Equal(123.5f, s.SpeedKmh);
        Assert.Equal(new Vec3(1, 2, 3), s.Velocity);
        Assert.Equal(1.25f, s.HeadingRad);
        Assert.Equal(new Vec3(11, 1, 22), s.Position);
        Assert.True(s.HasPosition);
    }

    [Fact]
    public void Parses_status_and_static_fields()
    {
        var gfx = Gfx().Int(4, 2);
        var stat = Stat()
            .Ascii(0, "1.1")
            .Ascii(15, "0.10.2")
            .Int(32, 3)
            .Float(128, 6.95f)
            .Float(132, 50.33f)
            .Ascii(136, "eifel_free_roam");

        var s = EvoParser.Parse(Phys().Bytes, gfx.Bytes, stat.Bytes);

        Assert.Equal(EvoStatus.Live, s.Status);
        Assert.Equal(EvoSession.Cruise, s.Session);
        Assert.Equal("1.1", s.SmVersion);
        Assert.Equal("0.10.2", s.GameVersion);
        Assert.Equal("eifel_free_roam", s.Track);
        Assert.Equal("", s.TrackConfiguration);
        Assert.Equal(50.33f, s.Latitude);
        Assert.Equal(6.95f, s.Longitude);
    }

    [Fact]
    public void HasPosition_false_when_contact_points_zero()
    {
        var s = EvoParser.Parse(Phys().Bytes, Gfx().Bytes, Stat().Bytes);

        Assert.False(s.HasPosition);
    }

    [Fact]
    public void Unknown_enum_values_do_not_throw()
    {
        var s = EvoParser.Parse(Phys().Bytes, Gfx().Int(4, 9).Bytes, Stat().Int(32, 42).Bytes);

        Assert.Equal((EvoStatus)9, s.Status);
        Assert.Equal((EvoSession)42, s.Session);
    }

    [Fact]
    public void Strings_stop_at_first_nul_and_full_length_strings_are_kept()
    {
        var stat = Stat().Ascii(136, new string('a', 33)).Ascii(169, "gp");

        var s = EvoParser.Parse(Phys().Bytes, Gfx().Bytes, stat.Bytes);

        Assert.Equal(new string('a', 33), s.Track);
        Assert.Equal("gp", s.TrackConfiguration);
    }
}
