using AcEvoGps.Calibration;

namespace AcEvoGps.Tests;

public class CalibrationTests
{
    static readonly Vec2[] Game = { new(0, 0), new(1000, 200), new(-500, 1500), new(2500, -800), new(300, 3000) };

    static List<(string, Vec2, Vec2)> Make(double rotDeg, double scale, bool mirror, double tx, double ty)
    {
        double r = rotDeg * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
        var pts = new List<(string, Vec2, Vec2)>();
        for (int i = 0; i < Game.Length; i++)
        {
            double gx = mirror ? -Game[i].X : Game[i].X, gy = Game[i].Y;
            pts.Add(($"P{i}", Game[i], new Vec2(scale * (c * gx - s * gy) + tx, scale * (s * gx + c * gy) + ty)));
        }
        return pts;
    }

    [Fact]
    public void Utm32_known_point()
    {
        // Reference: GDAL/PROJ gdaltransform -s_srs EPSG:4326 -t_srs EPSG:32632, input lon 6.9475 lat 50.3356
        var en = Utm32.FromLatLon(50.3356, 6.9475);

        Assert.InRange(en.X, 353935.580 - 1, 353935.580 + 1);
        Assert.InRange(en.Y, 5577959.682 - 1, 5577959.682 + 1);
    }

    [Fact]
    public void Utm32_round_trips()
    {
        var (lat, lon) = Utm32.ToLatLon(Utm32.FromLatLon(50.38, 6.93));

        Assert.InRange(lat, 50.38 - 1e-7, 50.38 + 1e-7);
        Assert.InRange(lon, 6.93 - 1e-7, 6.93 + 1e-7);
    }

    [Fact]
    public void Fit_recovers_known_transform()
    {
        var fit = SimilarityFit.Fit(Make(30, 1.0, false, 350000, 5577000));

        Assert.InRange(fit.Transform.Scale, 1 - 1e-6, 1 + 1e-6);
        Assert.InRange(fit.Transform.RotationRad, 30 * Math.PI / 180 - 1e-6, 30 * Math.PI / 180 + 1e-6);
        Assert.False(fit.Transform.Mirrored);
        Assert.True(fit.RmsM < 1e-6);
        var back = fit.Transform.Invert(fit.Transform.Apply(new Vec2(123, 456)));
        Assert.InRange(back.X, 123 - 1e-6, 123 + 1e-6);
        Assert.InRange(back.Y, 456 - 1e-6, 456 + 1e-6);
    }

    [Fact]
    public void Fit_handles_mirrored_axes()
    {
        var fit = SimilarityFit.Fit(Make(-75, 1.0, true, 352000, 5580000));

        Assert.True(fit.Transform.Mirrored);
        Assert.True(fit.RmsM < 1e-6);
        var p = fit.Transform.Apply(Game[3]);
        var expected = Make(-75, 1.0, true, 352000, 5580000)[3].Item3;
        Assert.InRange(p.X, expected.X - 1e-6, expected.X + 1e-6);
        Assert.InRange(p.Y, expected.Y - 1e-6, expected.Y + 1e-6);
    }

    [Fact]
    public void Fit_requires_three_points()
    {
        var ex = Assert.Throws<ArgumentException>(() => SimilarityFit.Fit(Make(0, 1, false, 0, 0).Take(2).ToList()));

        Assert.StartsWith("At least 3 calibration points are needed", ex.Message);
    }

    [Fact]
    public void Fit_reports_residuals()
    {
        var pts = Make(10, 1.0, false, 350000, 5577000);
        var (name, g, m) = pts[2];
        pts[2] = (name, g, new Vec2(m.X + 40, m.Y));

        var fit = SimilarityFit.Fit(pts);

        var worst = fit.Residuals.MaxBy(r => r.ResidualM);
        Assert.Equal("P2", worst.Name);
        Assert.True(worst.ResidualM > 20);
        Assert.Equal(5, fit.Residuals.Count);
    }

    [Fact]
    public void CalibrationFile_round_trips()
    {
        string path = Path.Combine(Path.GetTempPath(), $"cal-{Guid.NewGuid():N}.json");
        try
        {
            var fit = SimilarityFit.Fit(Make(30, 1.0, false, 350000, 5577000));
            CalibrationFile.Save(path, fit, Make(30, 1.0, false, 350000, 5577000), "1.1", "0.10.2");

            var loaded = CalibrationFile.Load(path);

            Assert.Equal("xz", loaded.GameAxes);
            Assert.Equal("EPSG:32632", loaded.Projection);
            Assert.Equal(5, loaded.Points.Count);
            Assert.InRange(loaded.Transform.RotationRad, fit.Transform.RotationRad - 1e-12, fit.Transform.RotationRad + 1e-12);
        }
        finally { File.Delete(path); }
    }
}
