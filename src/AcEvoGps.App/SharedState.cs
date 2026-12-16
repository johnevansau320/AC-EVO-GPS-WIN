using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AcEvoGps.App;

/// <summary>The PC's trip: destination, the waypoints still to come and the route mode.</summary>
public sealed record SharedTrip(StopPoint Dest, IReadOnlyList<StopPoint> Stops, string Mode);

/// <summary>
/// What the PC shares with the tablet and web app at /api/shared: its trip, which they mirror (one way, PC to client), and the roads marked
/// on it, which they also avoid and sign. <c>rev</c> is a hash of the rest, so it changes exactly when the content does.
/// </summary>
public static class SharedState
{
    public static string Json(SharedTrip? trip, IEnumerable<(long WayId, double X, double Z)> notDrivable, IEnumerable<(float X, float Z)> avoid)
    {
        static object P(StopPoint s) => new { x = Math.Round(s.X, 2), z = Math.Round(s.Z, 2), name = s.Name };
        var body = new
        {
            trip = trip == null ? null : new { dest = P(trip.Dest), stops = trip.Stops.Select(P).ToArray(), mode = trip.Mode },
            notDrivable = notDrivable.Select(n => new { wayId = n.WayId, x = Math.Round(n.X, 2), z = Math.Round(n.Z, 2) }).ToArray(),
            avoid = avoid.Select(a => new { x = Math.Round(a.X, 2), z = Math.Round(a.Z, 2) }).ToArray(),
        };
        string content = JsonSerializer.Serialize(body);
        string rev = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(content)))[..16].ToLowerInvariant();
        return "{\"rev\":\"" + rev + "\"," + content[1..];
    }
}
