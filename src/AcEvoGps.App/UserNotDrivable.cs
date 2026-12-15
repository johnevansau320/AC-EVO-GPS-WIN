using System.Text.Json;
using AcEvoGps.Map.Build;

namespace AcEvoGps.App;

/// <summary>
/// Roads the user marked as "not drivable in the game" (not-drivable.user.json, the same shape as the map's data/not-drivable.json, so a
/// list can be exported and sent to the map maintainer). The router never uses them.
/// </summary>
public sealed class UserNotDrivable
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    readonly string path;
    readonly List<NotDrivable.Entry> entries;

    public UserNotDrivable(string path)
    {
        this.path = path;
        entries = Read(path);
    }

    static List<NotDrivable.Entry> Read(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<List<NotDrivable.Entry>>(File.ReadAllText(path), Options) ?? new() : new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    public IReadOnlyList<NotDrivable.Entry> Entries => entries;

    public HashSet<long> WayIds => entries.Select(e => e.WayId).ToHashSet();

    /// <summary>Adds a way (nothing happens when it is already in the list) and saves the list.</summary>
    public void Add(long wayId, double lat, double lon, string note)
    {
        if (entries.Any(e => e.WayId == wayId)) return;
        entries.Add(new NotDrivable.Entry(wayId, Math.Round(lat, 6), Math.Round(lon, 6), note));
        Save();
    }

    public bool Remove(long wayId)
    {
        if (entries.RemoveAll(e => e.WayId == wayId) == 0) return false;
        Save();
        return true;
    }

    public void Clear() { entries.Clear(); Save(); }

    public void Export(string exportPath) => File.WriteAllText(exportPath, JsonSerializer.Serialize(entries, Options));

    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Export(path);
    }
}
