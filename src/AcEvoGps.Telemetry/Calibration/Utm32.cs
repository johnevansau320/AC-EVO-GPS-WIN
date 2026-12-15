namespace AcEvoGps.Calibration;

/// <summary>
/// WGS84 latitude/longitude to UTM zone 32N (EPSG:32632) and back, using Krüger's series to third order in n
/// (sub-millimetre within the zone, far better than the map needs).
/// </summary>
public static class Utm32
{
    const double A0 = 6378137.0, F = 1 / 298.257223563, K0 = 0.9996, E0 = 500000.0;
    const double Lon0 = 9.0 * Math.PI / 180; // central meridian of zone 32

    static readonly double N = F / (2 - F);
    static readonly double A = A0 / (1 + N) * (1 + N * N / 4 + Math.Pow(N, 4) / 64);
    static readonly double[] Alpha = { N / 2 - 2 * N * N / 3 + 5 * N * N * N / 16, 13 * N * N / 48 - 3 * N * N * N / 5, 61 * N * N * N / 240 };
    static readonly double[] Beta = { N / 2 - 2 * N * N / 3 + 37 * N * N * N / 96, N * N / 48 + N * N * N / 15, 17 * N * N * N / 480 };
    static readonly double[] Delta = { 2 * N - 2 * N * N / 3 - 2 * N * N * N, 7 * N * N / 3 - 8 * N * N * N / 5, 56 * N * N * N / 15 };
    static readonly double C = 2 * Math.Sqrt(N) / (1 + N);

    public static Vec2 FromLatLon(double lat, double lon)
    {
        double phi = lat * Math.PI / 180, dl = lon * Math.PI / 180 - Lon0;
        double sinPhi = Math.Sin(phi);
        double t = Math.Sinh(Math.Atanh(sinPhi) - C * Math.Atanh(C * sinPhi));
        double xi = Math.Atan2(t, Math.Cos(dl));
        double eta = Math.Atanh(Math.Sin(dl) / Math.Sqrt(1 + t * t));
        double e = eta, n = xi;
        for (int j = 1; j <= 3; j++)
        {
            e += Alpha[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
            n += Alpha[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
        }
        return new Vec2(E0 + K0 * A * e, K0 * A * n);
    }

    public static (double Lat, double Lon) ToLatLon(Vec2 en)
    {
        double xi = en.Y / (K0 * A), eta = (en.X - E0) / (K0 * A);
        double xiP = xi, etaP = eta;
        for (int j = 1; j <= 3; j++)
        {
            xiP -= Beta[j - 1] * Math.Sin(2 * j * xi) * Math.Cosh(2 * j * eta);
            etaP -= Beta[j - 1] * Math.Cos(2 * j * xi) * Math.Sinh(2 * j * eta);
        }
        double chi = Math.Asin(Math.Sin(xiP) / Math.Cosh(etaP));
        double phi = chi;
        for (int j = 1; j <= 3; j++) phi += Delta[j - 1] * Math.Sin(2 * j * chi);
        double lon = Lon0 + Math.Atan2(Math.Sinh(etaP), Math.Cos(xiP));
        return (phi * 180 / Math.PI, lon * 180 / Math.PI);
    }
}
