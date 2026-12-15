using AcEvoGps.Calibration;

namespace AcEvoGps.Map;

/// <summary>
/// The map's coordinate system: metres on UTM 32N, relative to (E0, N0). Map x = E - E0 (east), z = -(N - N0) (south),
/// the orientation the ETS2-ATS GPS map uses. A map point is a <see cref="Vec2"/> with X = x and Y = z.
/// </summary>
public sealed record MapFrame(double E0, double N0)
{
    /// <summary>Origin at the UTM position of the box's centre, rounded to whole kilometres.</summary>
    public static MapFrame ForBounds(double south, double west, double north, double east)
    {
        var c = Utm32.FromLatLon((south + north) / 2, (west + east) / 2);
        return new MapFrame(Math.Round(c.X / 1000) * 1000, Math.Round(c.Y / 1000) * 1000);
    }

    public Vec2 FromUtm(Vec2 en) => new(en.X - E0, -(en.Y - N0));

    public Vec2 ToUtm(Vec2 map) => new(map.X + E0, N0 - map.Y);

    public Vec2 ToMap(double lat, double lon) => FromUtm(Utm32.FromLatLon(lat, lon));

    public (double Lat, double Lon) ToLatLon(Vec2 map) => Utm32.ToLatLon(ToUtm(map));
}
