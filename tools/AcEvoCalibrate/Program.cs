// AcEvoCalibrate: fits the game -> UTM 32N transform from F9 markers in drive recordings.
// Usage: AcEvoCalibrate --places places.json --out calibration.json [--sm-version v] [--game-version v] <recording.csv>...
// places.json: [ { "name": "Adenau market square", "lat": 50.38, "lon": 6.93 } ]  (names must match the marker names exactly)
using System.Globalization;
using System.Text.Json;
using AcEvoGps;
using AcEvoGps.Calibration;
using AcEvoGps.Recording;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;

string? placesPath = null, outPath = null;
string smVersion = "", gameVersion = "";
var recordings = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--places" when i + 1 < args.Length: placesPath = args[++i]; break;
        case "--out" when i + 1 < args.Length: outPath = args[++i]; break;
        case "--sm-version" when i + 1 < args.Length: smVersion = args[++i]; break;
        case "--game-version" when i + 1 < args.Length: gameVersion = args[++i]; break;
        default: recordings.Add(args[i]); break;
    }
}
if (placesPath is null || outPath is null || recordings.Count == 0)
{
    Console.Error.WriteLine("Usage: AcEvoCalibrate --places places.json --out calibration.json [--sm-version v] [--game-version v] <recording.csv>...");
    return 2;
}

List<Place> places;
try
{
    places = JsonSerializer.Deserialize<List<Place>>(File.ReadAllText(placesPath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
             ?? new List<Place>();
}
catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Cannot read {placesPath}: {e.Message}");
    return 1;
}

// last marker of each name wins (a re-done marker replaces a bad one)
var markers = new Dictionary<string, Vec2>();
foreach (var file in recordings)
{
    IReadOnlyList<RecordedSample> rows;
    try { rows = RecordingReader.Read(file, w => Console.Error.WriteLine("Warning: " + w)); }
    catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"Cannot read {file}: {e.Message}");
        return 1;
    }
    foreach (var row in rows)
        if (row.Marker is { } m) markers[m] = new Vec2(row.Position.X, row.Position.Z);
}

var points = new List<(string Name, Vec2 Game, Vec2 Map)>();
foreach (var p in places)
    if (markers.TryGetValue(p.Name, out var g)) points.Add((p.Name, g, Utm32.FromLatLon(p.Lat, p.Lon)));

var unmatchedMarkers = markers.Keys.Where(k => places.All(p => p.Name != k)).ToList();
var unmatchedPlaces = places.Where(p => !markers.ContainsKey(p.Name)).Select(p => p.Name).ToList();
if (unmatchedMarkers.Count > 0) Console.WriteLine("Markers with no place: " + string.Join("; ", unmatchedMarkers));
if (unmatchedPlaces.Count > 0) Console.WriteLine("Places with no marker: " + string.Join("; ", unmatchedPlaces));

if (points.Count < 3)
{
    Console.Error.WriteLine($"At least 3 calibration points are needed; {points.Count} marker(s) matched a place.");
    return 1;
}

var fit = SimilarityFit.Fit(points);
Console.WriteLine($"{"Point",-40} {"residual m",10}");
foreach (var (name, r) in fit.Residuals.OrderByDescending(r => r.ResidualM)) Console.WriteLine($"{name,-40} {r,10:F2}");
var t = fit.Transform;
Console.WriteLine($"RMS {fit.RmsM:F2} m | scale {t.Scale:F5} | rotation {t.RotationRad * 180 / Math.PI:F3}° | mirrored {t.Mirrored} | t ({t.Tx:F1}, {t.Ty:F1})");
if (t.Scale < 0.98 || t.Scale > 1.02) Console.WriteLine("WARNING: scale is not close to 1 - the game's units may not be metres, or a marker is wrong.");

CalibrationFile.Save(outPath, fit, points, smVersion, gameVersion);
Console.WriteLine($"Wrote {Path.GetFullPath(outPath)}");
return 0;

sealed record Place(string Name, double Lat, double Lon);
