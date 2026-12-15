using System.Globalization;
using System.Text.Json;

namespace AcEvoGps.Map.Osm;

/// <summary>Reads Overpass API JSON (<c>[out:json]</c>): node, way and relation elements.</summary>
public static class OverpassReader
{
    static readonly IReadOnlyDictionary<string, string> NoTags = new Dictionary<string, string>();

    public static OsmData Read(Stream json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var nodes = new Dictionary<long, OsmNode>();
        var ways = new List<OsmWay>();
        var relations = new List<OsmRelation>();

        foreach (var e in root.GetProperty("elements").EnumerateArray())
        {
            string type = e.GetProperty("type").GetString() ?? "";
            long id = e.GetProperty("id").GetInt64();
            if (type == "node" && e.TryGetProperty("lat", out var lat))
            {
                var tags = Tags(e);
                // "out skel" may repeat a node without tags after it came with tags: keep the tagged copy
                if (!nodes.TryGetValue(id, out var old) || old.Tags.Count < tags.Count)
                    nodes[id] = new OsmNode(id, lat.GetDouble(), e.GetProperty("lon").GetDouble(), tags);
            }
            else if (type == "way" && e.TryGetProperty("nodes", out var refs))
            {
                ways.Add(new OsmWay(id, refs.EnumerateArray().Select(r => r.GetInt64()).ToList(), Tags(e)));
            }
            else if (type == "relation" && e.TryGetProperty("members", out var members))
            {
                var list = members.EnumerateArray()
                    .Select(m => new OsmMember(m.GetProperty("type").GetString() ?? "", m.GetProperty("ref").GetInt64(),
                        m.TryGetProperty("role", out var role) ? role.GetString() ?? "" : ""))
                    .ToList();
                relations.Add(new OsmRelation(id, list, Tags(e)));
            }
        }

        DateTimeOffset? ts = null;
        if (root.TryGetProperty("osm3s", out var meta) && meta.TryGetProperty("timestamp_osm_base", out var t)
            && DateTimeOffset.TryParse(t.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            ts = parsed.ToUniversalTime();

        // a way listed twice (it matched two parts of the query) is kept once
        var unique = ways.GroupBy(w => w.Id).Select(g => g.OrderByDescending(w => w.Tags.Count).First()).ToList();
        var uniqueRelations = relations.GroupBy(r => r.Id).Select(g => g.OrderByDescending(r => r.Tags.Count).First()).ToList();
        return new OsmData(nodes, unique, ts, uniqueRelations);
    }

    static IReadOnlyDictionary<string, string> Tags(JsonElement e)
    {
        if (!e.TryGetProperty("tags", out var tags)) return NoTags;
        var d = new Dictionary<string, string>();
        foreach (var p in tags.EnumerateObject()) d[p.Name] = p.Value.GetString() ?? "";
        return d;
    }
}
