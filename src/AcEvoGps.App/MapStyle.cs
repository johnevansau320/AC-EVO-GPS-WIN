using System.Windows.Media;
using AcEvoGps.Map.Build;

namespace AcEvoGps.App;

/// <summary>A map style's colours as #rrggbb. The web and Android apps carry the same values (checked through the web fixture).</summary>
public sealed record MapPalette(
    string Bg, string Farmland, string Grass, string Forest, string Residential, string Commercial, string Industrial, string Parking,
    string Water, string Building, string Waterway,
    string Road0, string Casing0, string Road1, string Casing1, string Road2, string Casing2, string Road3, string Casing3,
    string Text, string Halo)
{
    public string Area(AreaKind k) => k switch
    {
        AreaKind.Farmland => Farmland, AreaKind.Grass => Grass, AreaKind.Forest => Forest, AreaKind.Residential => Residential,
        AreaKind.Commercial => Commercial, AreaKind.Industrial => Industrial, AreaKind.Parking => Parking, AreaKind.Water => Water,
        _ => Building,
    };
}

/// <summary>The two map styles: OpenStreetMap (light, the default) and Dark (the ATS road-atlas look).</summary>
public static class MapStyles
{
    /// <summary>The order areas are filled in: land use first, then the fields, parks and woods it encloses, then parking, water and buildings
    /// (as the standard OSM map). The web and Android apps use the same order.</summary>
    public static readonly AreaKind[] AreaDrawOrder =
    {
        AreaKind.Residential, AreaKind.Commercial, AreaKind.Industrial, AreaKind.Farmland, AreaKind.Grass, AreaKind.Forest,
        AreaKind.Parking, AreaKind.Water, AreaKind.Building,
    };

    public static readonly MapPalette Osm = new(
        "#f2efe9", "#eef0d5", "#cdebb0", "#add19e", "#e0dfdf", "#f2dad9", "#ebdbe8", "#eeeeee", "#aad3df", "#d9d0c9", "#aad3df",
        "#ffffff", "#b0b0b0", "#fcd6a4", "#c08a40", "#e892a2", "#c0506a", "#ffffff", "#b0b0b0", "#282830", "#ffffff");

    public static readonly MapPalette Dark = new(
        "#222836", "#283040", "#2a3a3a", "#24382f", "#30374a", "#3a3446", "#34344a", "#38404f", "#1d4560", "#424a5c", "#2a5a7a",
        "#466080", "#1a202c", "#547296", "#1a202c", "#ecbe5a", "#785418", "#405876", "#1a202c", "#dce2ec", "#0a0c14");

    /// <summary>"dark" gives Dark; anything else gives OpenStreetMap.</summary>
    public static MapPalette For(string? style) => style == "dark" ? Dark : Osm;

    public static string Normalize(string? style) => style == "dark" ? "dark" : "osm";

    /// <summary>The palette by the shared key names (bg, farmland … road0, casing0 … text, halo).</summary>
    public static IReadOnlyDictionary<string, string> Hex(MapPalette p) => new Dictionary<string, string>
    {
        ["bg"] = p.Bg, ["farmland"] = p.Farmland, ["grass"] = p.Grass, ["forest"] = p.Forest, ["residential"] = p.Residential,
        ["commercial"] = p.Commercial, ["industrial"] = p.Industrial, ["parking"] = p.Parking, ["water"] = p.Water, ["building"] = p.Building,
        ["waterway"] = p.Waterway, ["road0"] = p.Road0, ["casing0"] = p.Casing0, ["road1"] = p.Road1, ["casing1"] = p.Casing1,
        ["road2"] = p.Road2, ["casing2"] = p.Casing2, ["road3"] = p.Road3, ["casing3"] = p.Casing3, ["text"] = p.Text, ["halo"] = p.Halo,
    };

    public static Color ToColor(string hex, byte alpha = 255) =>
        Color.FromArgb(alpha, Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16), Convert.ToByte(hex.Substring(5, 2), 16));
}
