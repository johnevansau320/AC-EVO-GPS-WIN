using System.IO.Compression;
using System.Text.Json;
using AcEvoGps.Calibration;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.Map.Package;

/// <summary>The map data package the apps download: acevo-mapdata-&lt;version&gt;.zip.</summary>
public static class MapPackage
{
    public const string AttributionShort = "Map data © OpenStreetMap contributors, ODbL";
    public const string AttributionText = "Map data © OpenStreetMap contributors, available under the Open Database License (ODbL).";

    public static string Create(string outDir, string mapBinPath, string playableAreaPath, string notDrivablePath, string? calibrationPath,
        string packageVersion, DateTimeOffset? osmTimestamp, double[] bbox, MapFrame frame)
    {
        if (bbox.Length != 4) throw new ArgumentException("bbox must be [south, west, north, east]", nameof(bbox));
        var area = PlayableArea.Load(playableAreaPath);   // validates
        NotDrivable.Load(notDrivablePath);                 // validates
        if (calibrationPath is not null) ValidateCalibration(calibrationPath);

        var manifest = new
        {
            packageVersion,
            mapFileVersion = MapFileWriter.FileVersion,
            osmTimestamp,
            created = DateTimeOffset.UtcNow,
            bbox,
            origin = new[] { frame.E0, frame.N0 },
            playableAreaProvisional = area.Provisional,
            hasCalibration = calibrationPath is not null,
            attribution = AttributionShort,
        };
        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });

        Directory.CreateDirectory(outDir);
        string zipPath = Path.Combine(outDir, $"acevo-mapdata-{packageVersion}.zip");
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(mapBinPath, "acevomap.bin");
            using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open())) w.Write(json);
            if (calibrationPath is not null) zip.CreateEntryFromFile(calibrationPath, "calibration.json");
            zip.CreateEntryFromFile(playableAreaPath, "playable-area.json");
            zip.CreateEntryFromFile(notDrivablePath, "not-drivable.json");
            using (var w = new StreamWriter(zip.CreateEntry("ATTRIBUTION.txt").Open()))
                w.Write(AttributionText + "\nhttps://www.openstreetmap.org/copyright\n");
        }
        return zipPath;
    }

    static void ValidateCalibration(string path)
    {
        CalibrationData? c;
        try { c = CalibrationFile.Load(path); }
        catch (JsonException e) { throw new InvalidDataException($"{path} is not a calibration file: {e.Message}", e); }
        if (c.Transform is null || c.Projection != "EPSG:32632" || !double.IsFinite(c.Transform.Scale) || c.Transform.Scale <= 0)
            throw new InvalidDataException($"{path} is not a usable calibration file (needs a transform with a positive scale, projection EPSG:32632)");
    }
}
