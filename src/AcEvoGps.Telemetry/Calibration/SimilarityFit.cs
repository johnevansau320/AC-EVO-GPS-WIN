namespace AcEvoGps.Calibration;

/// <summary>
/// Game plane to map plane: map = Scale · R(RotationRad) · (Mirrored ? (-x, y) : (x, y)) + (Tx, Ty).
/// </summary>
public sealed record Similarity2D(double Scale, double RotationRad, bool Mirrored, double Tx, double Ty)
{
    public Vec2 Apply(Vec2 game)
    {
        double gx = Mirrored ? -game.X : game.X, c = Math.Cos(RotationRad), s = Math.Sin(RotationRad);
        return new Vec2(Scale * (c * gx - s * game.Y) + Tx, Scale * (s * gx + c * game.Y) + Ty);
    }

    public Vec2 Invert(Vec2 map)
    {
        double dx = (map.X - Tx) / Scale, dy = (map.Y - Ty) / Scale, c = Math.Cos(RotationRad), s = Math.Sin(RotationRad);
        double gx = c * dx + s * dy, gy = -s * dx + c * dy;
        return new Vec2(Mirrored ? -gx : gx, gy);
    }
}

public sealed record FitResult(Similarity2D Transform, double RmsM, IReadOnlyList<(string Name, double ResidualM)> Residuals);

public static class SimilarityFit
{
    /// <summary>Least-squares similarity (closed form), tried plain and with the game X axis mirrored; the lower RMS wins.</summary>
    public static FitResult Fit(IReadOnlyList<(string Name, Vec2 Game, Vec2 Map)> points)
    {
        if (points.Count < 3) throw new ArgumentException($"At least 3 calibration points are needed (got {points.Count})", nameof(points));
        var plain = FitOnce(points, mirrored: false);
        var mirrored = FitOnce(points, mirrored: true);
        return mirrored.RmsM < plain.RmsM ? mirrored : plain;
    }

    static FitResult FitOnce(IReadOnlyList<(string Name, Vec2 Game, Vec2 Map)> pts, bool mirrored)
    {
        int n = pts.Count;
        double gcx = 0, gcy = 0, mcx = 0, mcy = 0;
        foreach (var p in pts)
        {
            gcx += mirrored ? -p.Game.X : p.Game.X; gcy += p.Game.Y;
            mcx += p.Map.X; mcy += p.Map.Y;
        }
        gcx /= n; gcy /= n; mcx /= n; mcy /= n;

        double a = 0, b = 0, gg = 0;
        foreach (var p in pts)
        {
            double gx = (mirrored ? -p.Game.X : p.Game.X) - gcx, gy = p.Game.Y - gcy;
            double mx = p.Map.X - mcx, my = p.Map.Y - mcy;
            a += gx * mx + gy * my;
            b += gx * my - gy * mx;
            gg += gx * gx + gy * gy;
        }
        double rot = Math.Atan2(b, a);
        double scale = Math.Sqrt(a * a + b * b) / gg;
        double c = Math.Cos(rot), s = Math.Sin(rot);
        double tx = mcx - scale * (c * gcx - s * gcy), ty = mcy - scale * (s * gcx + c * gcy);
        var t = new Similarity2D(scale, rot, mirrored, tx, ty);

        var residuals = new List<(string, double)>(n);
        double sum = 0;
        foreach (var p in pts)
        {
            var q = t.Apply(p.Game);
            double r = Math.Sqrt((q.X - p.Map.X) * (q.X - p.Map.X) + (q.Y - p.Map.Y) * (q.Y - p.Map.Y));
            residuals.Add((p.Name, r));
            sum += r * r;
        }
        return new FitResult(t, Math.Sqrt(sum / n), residuals);
    }
}
