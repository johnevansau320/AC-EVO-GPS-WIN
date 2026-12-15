using System.Globalization;

namespace AcEvoGps.Map.Build;

public enum Oneway { Both, Forward, Backward }

/// <param name="Grade">0 minor, 1 wide local, 2 expressway, 3 motorway (the ATS router's grades).</param>
/// <param name="Cls">0 local, 1 regional, 2 motorway.</param>
/// <param name="SpeedTagged">True when OSM's maxspeed gave the speed (the app shows a sign only then).</param>
public sealed record RoadAttrs(int Grade, int Cls, int SpeedKmh, bool SpeedTagged, float WidthM, Oneway Oneway, bool IsRoundabout, string? Name, string? Ref);

/// <summary>Which OSM ways are drivable roads, and their routing attributes.</summary>
public static class RoadRules
{
    sealed record Base(int Speed, int Grade, int Cls, float Width);

    static readonly Dictionary<string, Base> Table = new()
    {
        ["motorway"] = new(130, 3, 2, 11f),
        ["trunk"] = new(100, 2, 1, 9f),
        ["primary"] = new(100, 2, 1, 7.5f),
        ["secondary"] = new(80, 1, 1, 7f),
        ["tertiary"] = new(70, 1, 0, 6.5f),
        ["unclassified"] = new(60, 0, 0, 5.5f),
        ["residential"] = new(50, 0, 0, 5.5f),
        ["living_street"] = new(10, 0, 0, 4.5f),
        ["service"] = new(20, 0, 0, 4f),
    };

    static readonly HashSet<string> ExcludedService = new() { "parking_aisle", "driveway", "drive-through" };
    static readonly HashSet<string> Allowing = new() { "yes", "permissive", "destination", "designated", "customers", "discouraged" };
    static readonly HashSet<string> Denying = new() { "no", "private", "agricultural", "forestry", "delivery", "military", "emergency", "official" };

    public static bool IsRaceway(IReadOnlyDictionary<string, string> tags) =>
        tags.TryGetValue("highway", out var h) && h == "raceway";

    public static RoadAttrs? Classify(IReadOnlyDictionary<string, string> tags)
    {
        if (!tags.TryGetValue("highway", out var hw)) return null;
        bool link = hw.EndsWith("_link", StringComparison.Ordinal);
        string baseHw = link ? hw[..^5] : hw;
        if (!Table.TryGetValue(baseHw, out var b)) return null;
        if (link && b.Cls == 0 && baseHw != "tertiary") return null; // only motorway..tertiary have links
        if (hw == "service" && tags.TryGetValue("service", out var svc) && ExcludedService.Contains(svc)) return null;
        if (!MotorCarAllowed(tags)) return null;

        int speed = link ? Math.Max(40, b.Speed - 20) : b.Speed;
        float width = link ? 5f : b.Width;
        int? tagged = ParseMaxspeed(tags.GetValueOrDefault("maxspeed"));
        if (tagged is int t) speed = Math.Max(5, t);

        if (tags.TryGetValue("width", out var w) && float.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var wm) && wm > 0)
            width = wm;
        else if (tags.TryGetValue("lanes", out var l) && int.TryParse(l, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lanes) && lanes > 0)
            width = lanes * 3.25f;

        string? junction = tags.GetValueOrDefault("junction");
        bool roundabout = junction is "roundabout" or "circular";
        string? ow = tags.GetValueOrDefault("oneway");
        Oneway oneway = ow switch
        {
            "yes" or "true" or "1" => Oneway.Forward,
            "-1" or "reverse" => Oneway.Backward,
            "no" or "false" or "0" => Oneway.Both,
            _ => roundabout || baseHw == "motorway" ? Oneway.Forward : Oneway.Both,
        };

        return new RoadAttrs(b.Grade, b.Cls, speed, tagged.HasValue, width, oneway, roundabout,
            tags.GetValueOrDefault("name"), tags.GetValueOrDefault("ref"));
    }

    /// <summary>Most specific first (motorcar, motor_vehicle, access): a value that lets cars in decides yes, one that only
    /// admits no one or other vehicles (no, private, agricultural, ...) decides no, anything else defers to the less specific tag.</summary>
    static bool MotorCarAllowed(IReadOnlyDictionary<string, string> tags)
    {
        foreach (var key in new[] { "motorcar", "motor_vehicle", "access" })
        {
            if (!tags.TryGetValue(key, out var v)) continue;
            var values = v.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (values.Any(Allowing.Contains)) return true;
            if (values.Length > 0 && values.All(Denying.Contains)) return false;
        }
        return true;
    }

    /// <summary>km/h from an OSM maxspeed value, or null when it is not a usable number ("none", "signals", "walk", ...).</summary>
    public static int? ParseMaxspeed(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        int? best = null;
        foreach (var raw in value.Split(';'))
        {
            var part = raw.Trim();
            int? kmh = part switch
            {
                "DE:urban" => 50,
                "DE:rural" => 100,
                "DE:living_street" => 7,
                _ => null,
            };
            if (kmh is null)
            {
                bool mph = part.EndsWith("mph", StringComparison.OrdinalIgnoreCase);
                string num = mph ? part[..^3].Trim() : part.EndsWith("km/h") ? part[..^4].Trim() : part;
                if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n > 0 && n < 400)
                    kmh = (int)Math.Round(mph ? n * 1.609344 : n);
            }
            if (kmh is int k && (best is null || k < best)) best = k;
        }
        return best;
    }
}
