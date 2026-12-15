using System.Globalization;
using AcEvoGps.Calibration;

namespace AcEvoGps.App;

/// <summary>Developer tools: drive recording, driven traces on the map, and calibration points taken in the app.</summary>
public partial class MainWindow
{
    readonly DriveRecorder recorder = new(Path.Combine(AppSettings.DataDir, "recordings"));
    CalibrationPoints? calPoints;
    CalibrationPoints CalPoints => calPoints ??= new CalibrationPoints(AppSettings.DataDir);

    void ToggleRecording()
    {
        if (recorder.Recording) { recorder.Stop(); Toast("Recording stopped: " + Path.GetFileName(recorder.LastPath)); RefreshTraces(); }
        else { recorder.Start(); Toast("Recording the drive (free roam only)"); }
    }

    /// <summary>Loads the recorded drives onto the map (developer tools on, traces shown, a calibration and a map available).</summary>
    void RefreshTraces()
    {
        var cal = activeCal; var m = map;
        if (!cfg.DeveloperTools || !cfg.ShowTraces || cal == null || m == null) { mapView.Traces = Array.Empty<IReadOnlyList<(float X, float Z)>>(); return; }
        try { mapView.Traces = recorder.LoadTraces(cal, m.Frame); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Toast("Could not read the recordings: " + e.Message); }
    }

    /// <summary>The right-click menu offers a calibration point while the developer tools are on and the game is in free roam.</summary>
    bool CanTakeCalibrationPoint => cfg.DeveloperTools && map != null && telemetry.Latest is { HasPosition: true } s
        && s.Track == EvoLayout.FreeRoamTrack && s.TrackConfiguration == EvoLayout.FreeRoamConfiguration;

    /// <summary>The car's game position now, paired with the map point the user clicked.</summary>
    void AddCalibrationPoint(float x, float z)
    {
        var snap = telemetry.Latest;
        if (map == null || snap == null || !snap.HasPosition) { Toast("The game gives no position right now"); return; }
        var (lat, lon) = map.Frame.ToLatLon(new Vec2(x, z));
        CalPoints.Add("Point " + (CalPoints.Count + 1), new Vec2(snap.Position.X, snap.Position.Z), lat, lon);
        var fit = CalPoints.Refit(snap.SmVersion, snap.GameVersion);
        if (fit == null) { Toast($"Calibration point {CalPoints.Count} saved: {3 - CalPoints.Count} more needed"); return; }
        ApplyCalibration();
        // the newest point's own error shows a misplaced click at once (Settings > Developer tools > Remove last point)
        double res = fit.Residuals.Count > 0 ? fit.Residuals[^1].ResidualM : 0;
        Toast(CalibrationText() + $" - this point is {res.ToString("0.0", CultureInfo.InvariantCulture)} m off");
    }

    void ApplyCalibration()
    {
        activeCal = mapStore.ActiveCalibration();   // the telemetry thread converts with it from the next read on
        RefreshTraces();
    }

    void RemoveLastCalibrationPoint()
    {
        if (!CalPoints.RemoveLast()) { Toast("No calibration points to remove"); return; }
        var snap = telemetry.Latest;
        CalPoints.Refit(snap?.SmVersion ?? "", snap?.GameVersion ?? "");
        ApplyCalibration();
        Toast($"Point removed ({CalPoints.Count} left). " + CalibrationText());
    }

    void ResetCalibration()
    {
        CalPoints.Reset();
        ApplyCalibration();
        Toast("Your calibration points are deleted. " + CalibrationText());
    }

    string CalibrationText()
    {
        var cal = mapStore.ActiveCalibration();
        if (cal == null) return "Calibration: none";
        string src = File.Exists(mapStore.UserCalibrationPath) ? "" : " (from the map data)";
        return $"Calibration: {cal.Points.Count} points, RMS {cal.RmsM.ToString("0.0", CultureInfo.InvariantCulture)} m{src}";
    }
}
