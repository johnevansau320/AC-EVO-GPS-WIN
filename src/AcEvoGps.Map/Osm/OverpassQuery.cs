using System.Globalization;
using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.Osm;

/// <summary>
/// The maintainer's Overpass query: roads, addresses, places and points of interest, plus land use, water, buildings and
/// waterways for the background. Every statement carries its own bbox and there is no global [bbox:]: a global bbox would also
/// cut the recursion (&gt;), leaving area rings that cross the box edge with missing nodes.
/// </summary>
public static class OverpassQuery
{
    static readonly string[] AreaKeys = { "landuse", "natural", "leisure", "building", "waterway" };

    /// <param name="bbox">south, west, north, east in degrees.</param>
    public static string Build(double[] bbox)
    {
        if (bbox.Length != 4) throw new ArgumentException("bbox must be [south, west, north, east]", nameof(bbox));
        string b = "(" + string.Join(",", bbox.Select(v => v.ToString(CultureInfo.InvariantCulture))) + ")";
        var lines = new List<string>
        {
            $"way[\"highway\"]{b};",
            $"node[\"addr:housenumber\"]{b};",
            $"way[\"addr:housenumber\"]{b};",
            $"node[\"place\"]{b};",
            $"node[\"amenity\"]{b};",
            $"way[\"amenity\"~\"^(fuel|parking)$\"]{b};",
            $"node[\"tourism\"]{b};",
            $"node({SearchContent.NordschleifeEntryNodeId});",
        };
        foreach (var k in AreaKeys)
        {
            lines.Add($"way[\"{k}\"]{b};");
            lines.Add($"relation[\"type\"=\"multipolygon\"][\"{k}\"]{b};");
        }
        lines.Add($"relation[\"type\"=\"multipolygon\"][\"amenity\"=\"parking\"]{b};");
        return "[out:json][timeout:300];\n(\n" + string.Join("\n", lines.Select(l => "  " + l)) + "\n);\nout body;\n>;\nout skel qt;";
    }
}
