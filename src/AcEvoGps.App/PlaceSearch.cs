using System.Text.RegularExpressions;
using AcEvoGps.Map.Build;

namespace AcEvoGps.App;

public enum HitKind { Address, Street, Town, Place, Nordschleife }

/// <summary>A search result: Title "Hauptstraße 12", Subtitle "53518 Adenau" / "Street in Adenau" / "Fuel"; X, Z in the map frame.</summary>
public sealed record SearchHit(HitKind Kind, string Title, string Subtitle, float X, float Z);

/// <summary>
/// Finds addresses, streets, towns, places and the Nordschleife the way people type them: in any order, with or without commas,
/// umlauts written as ä, a or ae, ß as ss, "Str." for "Straße", and a house number anywhere. A house number that is not in the data
/// falls back to the street.
/// </summary>
public sealed class PlaceSearch
{
    sealed record Candidate(SearchHit Hit, string[] Words, string? Number, string SortKey);

    static readonly Regex HouseNumber = new(@"^\d{1,4}[a-z]?$", RegexOptions.CultureInvariant);
    static readonly string[] NordschleifeWords = { "nordschleife", "ring", "nurburgring", "touristenfahrten" };

    readonly Candidate? nordschleife;
    readonly List<Candidate> towns = new(), others = new();

    public PlaceSearch(MapData map)
    {
        if (map.Nordschleife is { } ns)
            nordschleife = new Candidate(new SearchHit(HitKind.Nordschleife, "Nordschleife", ns.Name, (float)ns.Pos.X, (float)ns.Pos.Y),
                Words(ns.Name).Concat(NordschleifeWords).Distinct().ToArray(), null, "");
        foreach (var c in map.Cities)
            towns.Add(new Candidate(new SearchHit(HitKind.Town, c.Name, "Town", c.X, c.Z), Words(c.Name), null, Normalize(c.Name)));
        towns.Sort((a, b) => string.CompareOrdinal(a.SortKey, b.SortKey));
        foreach (var a in map.Addresses)
        {
            string sub = string.IsNullOrEmpty(a.Postcode) ? a.Town : (a.Postcode + " " + a.Town).Trim();
            others.Add(new Candidate(new SearchHit(HitKind.Address, a.Street + " " + a.HouseNumber, sub, (float)a.Pos.X, (float)a.Pos.Y),
                Words(a.Street + " " + a.Town + " " + a.Postcode), Normalize(a.HouseNumber).Replace(" ", ""), ""));
        }
        foreach (var s in Streets(map))
            others.Add(new Candidate(new SearchHit(HitKind.Street, s.Name, s.Town.Length > 0 ? "Street in " + s.Town : "Street", s.X, s.Z),
                Words(s.Name + " " + s.Town), null, ""));
        foreach (var p in map.Places)
        {
            if (p.Kind == PlaceKind.Nordschleife) continue;
            string sub = p.Kind switch { PlaceKind.Fuel => "Fuel", PlaceKind.Parking => "Parking", _ => "Place" };
            string near = NearestTown(map, (float)p.Pos.X, (float)p.Pos.Y);
            if (near.Length > 0) sub += " near " + near;   // several "Aral" stations: say which one
            others.Add(new Candidate(new SearchHit(HitKind.Place, p.Name, sub, (float)p.Pos.X, (float)p.Pos.Y), Words(p.Name), null, ""));
        }
    }

    /// <summary>Named roads, one per (name, nearest town), at the middle of the longest edge of that name there.</summary>
    static IEnumerable<(string Name, string Town, float X, float Z)> Streets(MapData m)
    {
        var best = new Dictionary<(string, string), (float Len, float X, float Z)>();
        for (int e = 0; e < m.EdgeCount; e++)
        {
            string? name = m.EName[e];
            if (string.IsNullOrWhiteSpace(name)) continue;
            var (mx, mz) = Middle(m, e);
            var key = (name, NearestTown(m, mx, mz));
            if (!best.TryGetValue(key, out var cur) || m.ELen[e] > cur.Len) best[key] = (m.ELen[e], mx, mz);
        }
        return best.Select(kv => (kv.Key.Item1, kv.Key.Item2, kv.Value.X, kv.Value.Z));
    }

    static string NearestTown(MapData m, float x, float z)
    {
        string town = ""; float bd = float.MaxValue;
        foreach (var c in m.Cities)
        {
            float d = (c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z);
            if (d < bd) { bd = d; town = c.Name; }
        }
        return town;
    }

    static (float X, float Z) Middle(MapData m, int e)
    {
        float half = m.ELen[e] / 2, run = 0;
        for (int p = m.EPtStart[e] + 1; p < m.EPtStart[e + 1]; p++)
        {
            float dx = m.PtX[p] - m.PtX[p - 1], dz = m.PtZ[p] - m.PtZ[p - 1], d = MathF.Sqrt(dx * dx + dz * dz);
            if (run + d >= half && d > 0) { float t = (half - run) / d; return (m.PtX[p - 1] + t * dx, m.PtZ[p - 1] + t * dz); }
            run += d;
        }
        return (m.PtX[m.EPtStart[e]], m.PtZ[m.EPtStart[e]]);
    }

    /// <summary>Lower case, accents folded, ß as ss, ae/oe/ue as a/o/u.</summary>
    internal static string Normalize(string s) =>
        City.Normalize(s).Replace("ß", "ss").Replace("ae", "a").Replace("oe", "o").Replace("ue", "u");

    /// <summary>The words of a text, normalized; "Str." and "…str" become "strasse".</summary>
    internal static string[] Words(string text)
    {
        var words = new List<string>();
        foreach (var raw in Normalize(text).Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string w = raw;
            if (w.EndsWith("str.") || w.EndsWith("str")) w = w[..w.LastIndexOf("str", StringComparison.Ordinal)] + "strasse";
            w = w.Trim('.');
            if (w.Length > 0) words.Add(w);
        }
        return words.ToArray();
    }

    public IReadOnlyList<SearchHit> Find(string query, int max = 30)
    {
        var tokens = Words(query ?? "");
        if (tokens.Length == 0)
            return (nordschleife != null ? new[] { nordschleife } : Array.Empty<Candidate>()).Concat(towns).Take(max).Select(c => c.Hit).ToList();
        int ni = Array.FindIndex(tokens, t => HouseNumber.IsMatch(t));
        string? number = ni >= 0 ? tokens[ni] : null;
        var words = tokens.Where((_, i) => i != ni).ToArray();

        var hits = new List<(SearchHit Hit, int Score, int Rank)>();
        foreach (var c in (nordschleife != null ? new[] { nordschleife } : Array.Empty<Candidate>()).Concat(towns).Concat(others))
        {
            int rank = c.Hit.Kind switch
            {
                HitKind.Nordschleife => 0, HitKind.Town => 1, HitKind.Street => 3, HitKind.Place => 4,
                _ => number != null ? 2 : 5,   // an address: first when its number was typed, after its street otherwise
            };
            if (c.Hit.Kind == HitKind.Address && number != null && c.Number != number) continue;
            if (words.Length == 0 && c.Hit.Kind != HitKind.Address) continue;   // a number alone finds only addresses
            int score = 0; bool all = true;
            foreach (var t in words)
            {
                int best = 0;
                foreach (var w in c.Words)
                {
                    if (w == t) { best = 3; break; }
                    if (best == 0 && w.StartsWith(t, StringComparison.Ordinal)) best = 1;
                }
                if (best == 0) { all = false; break; }
                score += best;
            }
            if (all) hits.Add((c.Hit, score, rank));
        }
        return hits.OrderByDescending(h => h.Score).ThenBy(h => h.Rank).ThenBy(h => h.Hit.Title.Length)
            .ThenBy(h => h.Hit.Title, StringComparer.Ordinal).Take(max).Select(h => h.Hit).ToList();
    }
}
