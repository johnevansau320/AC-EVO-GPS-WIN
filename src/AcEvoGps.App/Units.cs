namespace AcEvoGps.App;

/// <summary>Numbers as shown: metric (the default) or imperial (miles, mph, feet). Inputs are always metric (metres, km, km/h).</summary>
public static class Units
{
    const float MPerMile = 1609.344f, MPerFoot = 0.3048f;
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    /// <summary>"metric" or "imperial": the user's choice in Settings.</summary>
    public static string Choice = "metric";
    public static bool Imperial => Choice == "imperial";

    public static string SpeedUnit => Imperial ? "mph" : "km/h";
    public static string DistUnit => Imperial ? "mi" : "km";
    public static string AltUnit => Imperial ? "ft" : "m";

    /// <summary>km/h -> the speed shown (km/h or mph).</summary>
    public static float Speed(float kmh) => Imperial ? kmh * 1000f / MPerMile : kmh;
    /// <summary>A speed shown (km/h or mph) -> km/h.</summary>
    public static float SpeedToKmh(float shown) => Imperial ? shown * MPerMile / 1000f : shown;
    /// <summary>km -> the long distance shown (km or miles).</summary>
    public static float Long(float km) => Imperial ? km * 1000f / MPerMile : km;
    public static float Alt(float metres) => Imperial ? metres / MPerFoot : metres;

    /// <summary>"12 km" / "7.5 mi" style, for a distance in km.</summary>
    public static string LongText(float km, string fmt = "N0") => Long(km).ToString(fmt, Inv) + " " + DistUnit;
    public static string SpeedText(float kmh) => Math.Round(Math.Max(0, Speed(kmh))).ToString(Inv) + " " + SpeedUnit;
    public static string AltText(float metres) => Math.Round(Alt(metres)).ToString(Inv) + " " + AltUnit;
    /// <summary>Short distance for the screen, from metres: "300 m" / "1.2 km" / "12 km", or "500 ft" / "0.3 mi" / "12 mi".</summary>
    public static string Short(float m)
    {
        if (!Imperial)
        {
            if (m < 1000f) return Math.Max(10, (int)MathF.Round(m / 10f) * 10) + " m";
            if (m < 10000f) return (m / 1000f).ToString("0.0", Inv) + " km";
            return (int)MathF.Round(m / 1000f) + " km";
        }
        float mi = m / MPerMile;
        if (mi < 0.1f) return Math.Max(50, (int)MathF.Round(m / MPerFoot / 50f) * 50) + " ft";
        if (mi < 10f) return mi.ToString("0.0", Inv) + " mi";
        return (int)MathF.Round(mi) + " mi";
    }

    /// <summary>Distance as spoken, from metres: "300 meters" / "1.5 kilometers", or "500 feet" / "half a mile" / "3 miles".</summary>
    public static string Spoken(float m)
    {
        if (!Imperial)
        {
            if (m < 950f) return Math.Max(50, (int)MathF.Round(m / 50f) * 50) + " meters";
            if (m < 10000f)
            {
                float half = MathF.Round(m / 500f) / 2f;
                return half.ToString("0.#", Inv) + " kilometers";
            }
            return (int)MathF.Round(m / 1000f) + " kilometers";
        }
        float mi = m / MPerMile;
        if (mi < 0.19f) return Math.Max(100, (int)MathF.Round(m / MPerFoot / 100f) * 100) + " feet";
        if (mi < 0.38f) return "a quarter mile";
        if (mi < 0.63f) return "half a mile";
        if (mi < 0.88f) return "three quarters of a mile";
        if (mi < 1.25f) return "1 mile";
        if (mi < 10f) return (MathF.Round(mi * 2f) / 2f).ToString("0.#", Inv) + " miles";
        return (int)MathF.Round(mi) + " miles";
    }
}
