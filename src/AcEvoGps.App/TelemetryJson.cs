using System.Text.Json;

namespace AcEvoGps.App;

/// <summary>The car's state as the JSON the phone and browser apps read (the field names of the ATS telemetry server, plus game.status).</summary>
public static class TelemetryJson
{
    public static string StatusKey(CarStatus s) => s switch
    {
        CarStatus.Driving => "driving",
        CarStatus.NotRunning => "notRunning",
        CarStatus.InMenus => "inMenus",
        CarStatus.NotFreeRoam => "notFreeRoam",
        CarStatus.Paused => "paused",
        _ => "noCalibration",
    };

    public static string From(CarState s) => JsonSerializer.Serialize(new
    {
        game = new { connected = s.HasPosition, paused = s.Paused || s.Status == CarStatus.Paused, gameName = s.GameName, status = StatusKey(s.Status) },
        truck = new
        {
            placement = new { x = (double)s.X, y = 0.0, z = (double)s.Z, heading = (double)s.ReportedHeadingDeg },   // heading: a fraction of a turn, counter-clockwise from north
            speed = (double)s.SpeedKmh,
        },
        navigation = new { speedLimit = s.SpeedLimitKmh },
    });
}
