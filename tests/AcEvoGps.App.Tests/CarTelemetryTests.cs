using AcEvoGps.Calibration;
using AcEvoGps.Map;

namespace AcEvoGps.App.Tests;

public class CarTelemetryTests
{
    static readonly MapFrame Frame = new(354000, 5581000);

    /// <summary>Scale 1, game axes turned 90° counter-clockwise, game origin at the frame origin.</summary>
    static readonly CalibrationData Cal = new("xz", new Similarity2D(1, Math.PI / 2, false, Frame.E0, Frame.N0), "EPSG:32632", 1.0,
        Array.Empty<CalibrationPoint>(), "1.0", "0.10", DateTimeOffset.UnixEpoch);

    static EvoSnapshot Snap(EvoStatus status = EvoStatus.Live, string track = EvoLayout.FreeRoamTrack, string config = EvoLayout.FreeRoamConfiguration,
        float x = 10, float z = 20, float headingRad = 0, bool hasPosition = true) =>
        new(1, status, EvoSession.Unknown, new Vec3(x, 312.5f, z), hasPosition, headingRad, new Vec3(0, 0, 0), 87.5f,
            "1.0", "0.10", track, config, 0, 0);

    [Theory]
    [InlineData(CarStatus.NoCalibration, "No calibration")]
    [InlineData(CarStatus.NotRunning, "AC EVO not running")]
    [InlineData(CarStatus.InMenus, "drive in free roam")]
    [InlineData(CarStatus.NotFreeRoam, "drive in free roam")]
    public void No_position_message_names_the_cause(CarStatus status, string expected)
    {
        Assert.Contains(expected, MainWindow.NoPositionText(status));
    }

    [Fact]
    public void Driving_maps_position_through_calibration()
    {
        // game (10, 20) turned 90°: UTM (E0 - 20, N0 + 10), so map x = -20, z = -(10)
        var s = CarTelemetry.Convert(Snap(), Cal, Frame);

        Assert.Equal(CarStatus.Driving, s.Status);
        Assert.True(s.HasPosition);
        Assert.True(s.Connected);
        Assert.InRange(s.X, -20.01f, -19.99f);
        Assert.InRange(s.Z, -10.01f, -9.99f);
        Assert.Equal(312.5f, s.Y);
        Assert.Equal(87.5f, s.SpeedKmh);
        Assert.Equal("ACEVO", s.GameName);
    }

    [Fact]
    public void Heading_follows_calibration_rotation()
    {
        // heading 0 drives along game +Z; turned 90° that is UTM west, a quarter turn counter-clockwise from north: 0.25
        var s = CarTelemetry.Convert(Snap(headingRad: 0), Cal, Frame);
        Assert.InRange(s.ReportedHeadingDeg, 0.248f, 0.252f);

        // heading +90° drives along game -X; turned 90° that is UTM south: 0.5
        var s2 = CarTelemetry.Convert(Snap(headingRad: MathF.PI / 2), Cal, Frame);
        Assert.InRange(s2.ReportedHeadingDeg, 0.498f, 0.502f);

        // with no rotation, game +Z is UTM north: 0 (or 1)
        var straight = Cal with { Transform = new Similarity2D(1, 0, false, Frame.E0, Frame.N0) };
        float h = CarTelemetry.Convert(Snap(headingRad: 0), straight, Frame).ReportedHeadingDeg;
        Assert.True(h < 0.002f || h > 0.998f, h.ToString());
    }

    public static IEnumerable<object?[]> States() => new[]
    {
        new object?[] { null, CarStatus.NotRunning },
        new object?[] { Snap(EvoStatus.Off), CarStatus.InMenus },
        new object?[] { Snap(EvoStatus.Replay), CarStatus.InMenus },
        new object?[] { Snap(track: "Spa", config: "GP"), CarStatus.NotFreeRoam },
        new object?[] { Snap(config: "Nordschleife"), CarStatus.NotFreeRoam },
        new object?[] { Snap(EvoStatus.Pause), CarStatus.Paused },
        new object?[] { Snap(), CarStatus.Driving },
        new object?[] { Snap(hasPosition: false), CarStatus.InMenus },
    };

    [Theory]
    [MemberData(nameof(States))]
    public void Status_follows_game_state(EvoSnapshot? snap, CarStatus expected)
    {
        var s = CarTelemetry.Convert(snap, Cal, Frame);

        Assert.Equal(expected, s.Status);
        Assert.Equal(snap != null, s.Connected);
        Assert.Equal(expected is CarStatus.Driving or CarStatus.Paused, s.HasPosition);
        Assert.Equal(expected == CarStatus.Paused, s.Paused);
    }

    [Fact]
    public void Without_calibration_there_is_no_position()
    {
        var s = CarTelemetry.Convert(Snap(), null, Frame);

        Assert.Equal(CarStatus.NoCalibration, s.Status);
        Assert.False(s.HasPosition);
        Assert.Equal(0, s.X); Assert.Equal(0, s.Z);
        foreach (float v in new[] { s.X, s.Y, s.Z, s.ReportedHeadingDeg, s.SpeedKmh }) Assert.True(float.IsFinite(v));
    }

    [Fact]
    public void A_broken_calibration_gives_no_position_not_nan()
    {
        var bad = Cal with { Transform = new Similarity2D(double.NaN, 0, false, 0, 0) };

        var s = CarTelemetry.Convert(Snap(), bad, Frame);

        Assert.Equal(CarStatus.NoCalibration, s.Status);
        Assert.False(s.HasPosition);
        foreach (float v in new[] { s.X, s.Z, s.ReportedHeadingDeg }) Assert.True(float.IsFinite(v));
    }
}
