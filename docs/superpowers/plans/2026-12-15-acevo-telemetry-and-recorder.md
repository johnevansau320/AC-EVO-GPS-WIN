# AC EVO GPS — Plan 1: Telemetry, probe, drive recorder and calibration

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove AC EVO publishes the player's live position in free roam, then give the owner a recorder that logs drives with named markers, and fit the game→map calibration from those markers.

**Architecture:** A small .NET 8 class library (`AcEvoGps.Telemetry`) parses the three AC EVO shared-memory blocks from raw bytes (pure, unit-tested) and attaches to them read-only via Win32 `OpenFileMappingW`. Three console tools sit on it: `AcEvoProbe` (the throwaway spike), `AcEvoRecorder` (drive logs with hotkey markers) and `AcEvoCalibrate` (fits a 2D similarity transform from markers to UTM 32N). The library is what the Windows app (plan 3) will consume.

**Tech Stack:** C# / .NET 8 (SDK 8.0.425 is installed), xUnit, System.Speech 8.0.0 (recorder announcements), Win32 P/Invoke (`OpenFileMappingW`, `MapViewOfFile`, `GetAsyncKeyState`).

**Spec:** `docs/superpowers/specs/2026-12-15-acevo-satnav-design.md`

**This is plan 1 of 5.** Later plans, each written after the previous one lands: (2) map data package + map builder (OSM extract, playable area, not-drivable list, address index, `acevomap.bin`); (3) Windows app (fork of ETS2-ATS-GPS-Win on plans 1–2); (4) web app; (5) Android app + release. **Task 3 is a gate:** if the probe shows no live position in free roam, stop and report to the owner before any later task or plan.

## Global Constraints

- Repo: `ACEVO-GPS-Win` (new, GPL-3.0 like the ATS repos); all paths below are relative to its root. Solution `AcEvoGps.sln`.
- Target `net8.0-windows`; `Nullable` and `ImplicitUsings` enabled; root namespace `AcEvoGps`.
- No NuGet packages beyond `System.Speech` 8.0.0 and the xUnit test packages.
- Shared-memory names, opened **read-only and never created**: `Local\acevo_pmf_physics`, `Local\acevo_pmf_graphics`, `Local\acevo_pmf_static`. Map sizes 4096 / 8192 / 2048 bytes.
- Pack-4 layout (from the community header `ks::SPageFile*Evo`): physics `packetId` int32 @0, `speedKmh` float @28, `velocity` float[3] @32, `heading` float (rad) @208, `tyreContactPoint` float[4][3] (world m) @420. Graphics `packetId` @0, `status` int32 @4 (0 OFF, 1 REPLAY, 2 LIVE, 3 PAUSE). Static `sm_version` char[15] @0, `ac_evo_version` char[15] @15, `session` int32 @32 (-1 unknown, 0 time attack, 1 race, 2 hot stint, 3 cruise), `longitude` float @128, `latitude` float @132, `track` char[33] @136, `track_configuration` char[33] @169.
- The player's world position = mean of the four `tyreContactPoint`s.
- Recordings and outputs are UTF-8 (place names like "Nürburg").
- Map projection: UTM zone 32N (EPSG:32632), WGS84.

## Review Focus

1. **Game not running** (mappings absent): tools print "AC EVO not running", retry every 2 s, never create the mappings, never crash. → Task 2 test `TryOpen_returns_false_when_game_not_running`.
2. **Game running but not driving** (menus, `status` ≠ LIVE, contact points all zero): nothing is recorded and no fake (0,0,0) position is used. → Task 1 `HasPosition_false_when_contact_points_zero`, Task 4 `Recorder_skips_samples_when_not_live`.
3. **Game closed or crashed mid-recording:** the recording file is complete up to the last sample (flushed per line), the recorder waits for the game again and appends to the same file. → Task 4 `Writer_flushes_every_line`.
4. **More F9 presses than planned marker names:** extra markers get `Marker 7`, `Marker 8`… instead of failing. → Task 4 `MarkerQueue_falls_back_to_numbered_names`.
5. **Calibration with too few or bad points** (<3 markers, a marker typed at the wrong place): calibration refuses below 3 points, and reports per-point residuals so a bad marker stands out. Mirrored axes are handled. → Task 5 tests `Fit_requires_three_points`, `Fit_reports_residuals`, `Fit_handles_mirrored_axes`.

---

### Task 1: Solution, snapshot model and block parser

**Files:**
- Create: `AcEvoGps.sln`, `src/AcEvoGps.Telemetry/AcEvoGps.Telemetry.csproj`, `src/AcEvoGps.Telemetry/EvoLayout.cs`, `src/AcEvoGps.Telemetry/EvoSnapshot.cs`, `src/AcEvoGps.Telemetry/EvoParser.cs`, `tests/AcEvoGps.Telemetry.Tests/AcEvoGps.Telemetry.Tests.csproj`, `tests/AcEvoGps.Telemetry.Tests/EvoParserTests.cs`, `tests/AcEvoGps.Telemetry.Tests/BlockBuilder.cs` (test helper that writes values at offsets into zeroed byte arrays), `.gitignore` (bin/obj/publish/recordings), `LICENSE` (GPL-3.0), `README.md` (one paragraph: what this repo is, how to build/test)

**Interfaces:**
- Produces:
  - `public readonly record struct Vec3(float X, float Y, float Z)`
  - `public enum EvoStatus { Off = 0, Replay = 1, Live = 2, Pause = 3 }`
  - `public enum EvoSession { Unknown = -1, TimeAttack = 0, Race = 1, HotStint = 2, Cruise = 3 }`
  - `public sealed record EvoSnapshot(int PhysicsPacketId, EvoStatus Status, EvoSession Session, Vec3 Position, bool HasPosition, float HeadingRad, Vec3 Velocity, float SpeedKmh, string SmVersion, string GameVersion, string Track, string TrackConfiguration, float Latitude, float Longitude)`
  - `public static class EvoLayout` — the offsets and sizes from Global Constraints as `const int`s (`PhysicsSize = 4096`, `GraphicsSize = 8192`, `StaticSize = 2048`, `PhysPacketId = 0`, `PhysSpeedKmh = 28`, …).
  - `public static EvoSnapshot EvoParser.Parse(ReadOnlySpan<byte> physics, ReadOnlySpan<byte> graphics, ReadOnlySpan<byte> stat)`

- [ ] **Step 1: Create the solution and both projects** (`dotnet new sln`, `dotnet new classlib`, `dotnet new xunit`, add the reference), set the constraints from Global Constraints in the csproj. Run `dotnet build` — expect `Build succeeded`.

- [ ] **Step 2: Write the failing tests** in `EvoParserTests.cs`:

```csharp
[Fact] public void Parses_physics_fields()
{   // packetId 77, speed 123.5, velocity (1,2,3), heading 1.25, contact points at (10,1,20),(12,1,20),(10,1,24),(12,1,24)
    var s = EvoParser.Parse(phys, gfx, stat);
    Assert.Equal(77, s.PhysicsPacketId);
    Assert.Equal(123.5f, s.SpeedKmh);
    Assert.Equal(new Vec3(1, 2, 3), s.Velocity);
    Assert.Equal(1.25f, s.HeadingRad);
    Assert.Equal(new Vec3(11, 1, 22), s.Position);   // mean of the four contact points
    Assert.True(s.HasPosition);
}
[Fact] public void Parses_status_and_static_fields()
{   // graphics status 2; static sm_version "1.1", ac_evo_version "0.10.2", session 3, lon 6.95, lat 50.33, track "eifel_free_roam", config ""
    Assert.Equal(EvoStatus.Live, s.Status);
    Assert.Equal(EvoSession.Cruise, s.Session);
    Assert.Equal("1.1", s.SmVersion); Assert.Equal("0.10.2", s.GameVersion);
    Assert.Equal("eifel_free_roam", s.Track); Assert.Equal("", s.TrackConfiguration);
    Assert.Equal(50.33f, s.Latitude); Assert.Equal(6.95f, s.Longitude);
}
[Fact] public void HasPosition_false_when_contact_points_zero() { /* all-zero blocks */ Assert.False(s.HasPosition); }
[Fact] public void Unknown_enum_values_do_not_throw() { /* status 9, session 42 */ Assert.Equal((EvoStatus)9, s.Status); }
[Fact] public void Strings_stop_at_first_nul_and_full_length_strings_are_kept() { /* track = 33 'a's, no NUL */ Assert.Equal(new string('a', 33), s.Track); }
```

- [ ] **Step 3: Run** `dotnet test` — expect FAIL (`EvoParser` does not exist).

- [ ] **Step 4: Implement** `EvoLayout`, `EvoSnapshot`, `EvoParser.Parse` using `BinaryPrimitives.ReadInt32LittleEndian` / `ReadSingleLittleEndian`; strings are ASCII up to the first NUL or the field length. `HasPosition` is false when all four contact points are exactly zero.

- [ ] **Step 5: Run** `dotnet test` — expect all 5 PASS.

- [ ] **Step 6: Commit** — `git init`, then `git add -A && git commit -m "Telemetry: AC EVO block parser"`.

---

### Task 2: Read-only shared-memory source

**Files:**
- Create: `src/AcEvoGps.Telemetry/EvoSharedMemory.cs`, `src/AcEvoGps.Telemetry/Native.cs` (P/Invoke: `OpenFileMappingW`, `MapViewOfFile`, `UnmapViewOfFile`, `CloseHandle`, `FILE_MAP_READ = 0x0004`)
- Test: `tests/AcEvoGps.Telemetry.Tests/EvoSharedMemoryTests.cs`

**Interfaces:**
- Consumes: `EvoParser.Parse`, `EvoLayout` sizes (Task 1).
- Produces: `public sealed class EvoSharedMemory : IDisposable` with `public bool TryOpen()` (true only when all three mappings exist), `public bool IsOpen { get; }`, `public bool TryRead(out EvoSnapshot snapshot)`, `public void Dispose()`.

- [ ] **Step 1: Write the failing tests:**

```csharp
[Fact] public void TryOpen_returns_false_when_game_not_running()
{   // precondition: AC EVO is not running on the test machine (skip with a message if Process.GetProcessesByName("AssettoCorsaEVO") is non-empty)
    using var m = new EvoSharedMemory();
    Assert.False(m.TryOpen());
    Assert.False(m.IsOpen);
    Assert.False(m.TryRead(out _));
}
[Fact] public void TryOpen_never_creates_the_mapping()
{   // after a failed TryOpen, OpenFileMappingW for Local\acevo_pmf_physics still fails with ERROR_FILE_NOT_FOUND (2)
}
```

- [ ] **Step 2: Run** `dotnet test --filter EvoSharedMemoryTests` — expect FAIL (type missing).

- [ ] **Step 3: Implement.** Map each view with its size from `EvoLayout`. `TryRead` copies the three views into reused byte arrays; torn-read guard: read physics `packetId`, copy, read `packetId` again, retry up to 3 times if they differ. If a mapped view reads as fully zero after previously being live, keep returning snapshots (the parser marks `HasPosition` false). If any read raises (game closed), dispose views and return false so callers re-`TryOpen`.

- [ ] **Step 4: Run** `dotnet test` — expect all PASS.

- [ ] **Step 5: Commit** `"Telemetry: read-only shared-memory attach"`.

---

### Task 3: AcEvoProbe spike and the free-roam gate

**Files:**
- Create: `tools/AcEvoProbe/AcEvoProbe.csproj` (console, references the library), `tools/AcEvoProbe/Program.cs`, `src/AcEvoGps.Telemetry/CoordScan.cs`
- Test: `tests/AcEvoGps.Telemetry.Tests/CoordScanTests.cs`
- Create after the owner's session: `docs/findings/telemetry-probe.md`

**Interfaces:**
- Consumes: `EvoSharedMemory`, `EvoSnapshot`.
- Produces: `public static IReadOnlyList<int> CoordScan.FindTriples(ReadOnlySpan<byte> block, Vec3 target, float tolerance)` — 4-byte-aligned offsets where three consecutive floats are each within `tolerance` of `target`. `EvoSharedMemory` also gets `public ReadOnlySpan<byte> RawGraphics` for the scan.

- [ ] **Step 1: Write the failing tests:** `FindTriples_finds_triple_at_offset` (target (100,5,-200) written at offset 1236 of an 8192-byte block, tolerance 2 → `[1236]`), `FindTriples_ignores_far_values` (→ empty), `FindTriples_ignores_NaN`.

- [ ] **Step 2: Run** — FAIL. **Step 3: Implement** `CoordScan.FindTriples`. **Step 4: Run** — PASS.

- [ ] **Step 5: Implement the probe.** Every 200 ms, one line: `status session track/config | pos x y z | heading° | velocity-heading° | speed km/h | packet`, where velocity-heading = `atan2(vx, vz)` in degrees (to see whether `heading` matches the direction of travel and which axes are horizontal). On start and on every change, print `sm_version`, `ac_evo_version`, `track`, `track_configuration`, lat/lon. Key `S` runs `CoordScan.FindTriples(RawGraphics, Position, 2f)` and prints the offsets (expected: the `car_coordinates` slot of the player). Key `Q` quits. When not running: `AC EVO not running — waiting…` every 2 s.

- [ ] **Step 6: Run** `dotnet run --project tools/AcEvoProbe` with the game closed — expect the waiting line, no exception.

- [ ] **Step 7: Commit** `"Probe: live position spike"`.

- [ ] **Step 8: GATE — owner session.** Ask the owner to start a free-roam session, run the probe, and (a) sit still, (b) drive ~200 m straight on a known road, (c) press `S` once while driving. Record in `docs/findings/telemetry-probe.md`: is the position populated in free roam (yes/no); the values of `status`, `session`, `track`, `track_configuration`, `sm_version`, `ac_evo_version`; which two axes change while driving level (expected X and Z) and that the distance moved matches the speed × time (metres or not); whether `heading` agrees with velocity-heading (and its sign/zero direction); scan offsets. **If the position is not populated in free roam, stop here and report to the owner.** Otherwise update `EvoLayout`/README with any corrections, commit `"Findings: free-roam telemetry"`.

---

### Task 4: AcEvoRecorder

**Files:**
- Create: `src/AcEvoGps.Telemetry/Recording/RecordingWriter.cs`, `src/AcEvoGps.Telemetry/Recording/MarkerQueue.cs`, `src/AcEvoGps.Telemetry/Recording/SampleGate.cs`, `src/AcEvoGps.Telemetry/Recording/RecordingReader.cs`, `tools/AcEvoRecorder/AcEvoRecorder.csproj` (references `System.Speech` 8.0.0), `tools/AcEvoRecorder/Program.cs`, `tools/AcEvoRecorder/markers.example.txt`
- Test: `tests/AcEvoGps.Telemetry.Tests/RecordingTests.cs`

**Interfaces:**
- Consumes: `EvoSharedMemory`, `EvoSnapshot`, `Vec3`.
- Produces:
  - File format (CSV, UTF-8, header line exactly): `utc_ms,x,y,z,heading_rad,speed_kmh,marker` — numbers with invariant culture, `marker` empty except on marker rows; marker names containing `,` or `"` are quoted CSV-style.
  - `public sealed class RecordingWriter : IDisposable` — `RecordingWriter(string path)` (creates with header, or appends to an existing file without a second header), `void WriteSample(long utcMs, EvoSnapshot s, string? marker = null)`; flushes after every line.
  - `public sealed record RecordedSample(long UtcMs, Vec3 Position, float HeadingRad, float SpeedKmh, string? Marker)`; `public static IReadOnlyList<RecordedSample> RecordingReader.Read(string path)`.
  - `public sealed class MarkerQueue` — `MarkerQueue(IEnumerable<string> plannedNames)`, `string Next()` (planned names in order, then `Marker N` where N counts all markers taken so far, 1-based), `string? Peek()`.
  - `public sealed class SampleGate` — `SampleGate(TimeSpan minInterval, float minDistanceM)`, `bool ShouldRecord(long utcMs, EvoSnapshot s)`: false unless `Status == Live` and `HasPosition`; true for the first live sample, then when ≥ `minInterval` elapsed **or** moved ≥ `minDistanceM` (horizontal X/Z distance) since the last recorded sample. Recorder uses 500 ms / 10 m.

- [ ] **Step 1: Write the failing tests:**
  - `Writer_writes_header_once_and_appends` (write, dispose, reopen, write → one header, two rows)
  - `Writer_flushes_every_line` (after `WriteSample`, read the file with `FileShare.ReadWrite` while the writer is open → row present)
  - `Writer_and_reader_round_trip_unicode_marker` (marker `Nürburg, Burg` survives)
  - `MarkerQueue_returns_planned_names_in_order` (`["Adenau church", "Döttinger Höhe gate"]`)
  - `MarkerQueue_falls_back_to_numbered_names` (2 planned, 3rd call → `Marker 3`)
  - `Recorder_skips_samples_when_not_live` (status Pause → false; Live without position → false)
  - `Gate_records_on_time_or_distance` (Live at t=0 → true; t=100 ms moved 1 m → false; t=600 ms → true; t=700 ms moved 15 m → true)

- [ ] **Step 2: Run** — FAIL. **Step 3: Implement** the four classes. **Step 4: Run** — PASS.

- [ ] **Step 5: Implement the recorder tool.** `AcEvoRecorder [--markers markers.txt] [--out recordings\<yyyy-MM-dd_HHmm>.csv]`. `markers.txt`: one planned name per line, `#` comments, blank lines ignored. Loop at 50 ms: attach/re-attach like the probe; record through `SampleGate`. **F9** (polled with `GetAsyncKeyState`, edge-detected, works while the game has focus): write a marker row at the current position with `MarkerQueue.Next()` and speak `"Marked <name>. Next: <peek>"` (or `"Marked <name>."` when the list is used up) with `System.Speech`. Ignore F9 without a live position and say `"No position"`. Console shows status, samples written, last marker. Game closed → `"AC EVO closed — waiting"`, keep the same file and append when it returns. `markers.example.txt` lists ~8 suggested spots across the free-roam area (e.g. Adenau market square, Nürburg castle car park, Döttinger Höhe Touristenfahrten gate, Breidscheid bridge, Quiddelbacher Höhe bridge, Wehrseifen, Müllenbach, Herschbroich) with a comment telling the owner to stop the car centred on the road at each spot before pressing F9.

- [ ] **Step 6: Run** with the game closed — expect the waiting line; Ctrl+C exits cleanly with the file closed.

- [ ] **Step 7: Commit** `"Recorder: drive logs with F9 markers"`.

---

### Task 5: Calibration fit (AcEvoCalibrate)

**Files:**
- Create: `src/AcEvoGps.Telemetry/Calibration/Utm32.cs`, `src/AcEvoGps.Telemetry/Calibration/SimilarityFit.cs`, `src/AcEvoGps.Telemetry/Calibration/CalibrationFile.cs`, `tools/AcEvoCalibrate/AcEvoCalibrate.csproj`, `tools/AcEvoCalibrate/Program.cs`, `tools/AcEvoCalibrate/places.example.json`
- Test: `tests/AcEvoGps.Telemetry.Tests/CalibrationTests.cs`

**Interfaces:**
- Consumes: `RecordingReader.Read`, `RecordedSample` (Task 4).
- Produces:
  - `public readonly record struct Vec2(double X, double Y)`
  - `public static Vec2 Utm32.FromLatLon(double lat, double lon)` (Easting, Northing, zone 32N, WGS84, standard Krüger series) and `public static (double Lat, double Lon) Utm32.ToLatLon(Vec2 en)`.
  - `public sealed record Similarity2D(double Scale, double RotationRad, bool Mirrored, double Tx, double Ty)` with `Vec2 Apply(Vec2 game)` and `Vec2 Invert(Vec2 map)`.
  - `public sealed record FitResult(Similarity2D Transform, double RmsM, IReadOnlyList<(string Name, double ResidualM)> Residuals)`
  - `public static FitResult SimilarityFit.Fit(IReadOnlyList<(string Name, Vec2 Game, Vec2 Map)> points)` — throws `ArgumentException("At least 3 calibration points are needed")` below 3; closed-form least squares (Umeyama) fitted both plain and with the game X axis mirrored, keeping the lower RMS.
  - `calibration.json` (consumed by plan 2): `{ "gameAxes": "xz", "transform": { "scale", "rotationRad", "mirrored", "tx", "ty" }, "projection": "EPSG:32632", "rmsM", "points": [ { "name", "game": [x, z], "lat", "lon", "residualM" } ], "smVersion", "gameVersion", "created" }`; `CalibrationFile.Save(string path, FitResult fit, …)` / `Load(string path)`.

- [ ] **Step 1: Write the failing tests:**
  - `Utm32_known_point` — Nürburgring area: lat 50.3356, lon 6.9475 → easting within 1 m of the value computed by a reference implementation (put the expected E/N in the test, computed once with pyproj or an online EPSG:32632 converter, and note the source in a comment); and `ToLatLon(FromLatLon(p))` round-trips within 1e-7°.
  - `Fit_recovers_known_transform` — map = rotate 30°, scale 1.0, translate (350000, 5577000) of 5 game points → scale 1 ± 1e-6, rotation 30° ± 1e-6, RMS < 1e-6.
  - `Fit_handles_mirrored_axes` — same with game X negated → `Mirrored == true`, RMS < 1e-6.
  - `Fit_requires_three_points` — 2 points → `ArgumentException`.
  - `Fit_reports_residuals` — 5 points, one displaced by 40 m → that point's residual is the largest and > 20 m.

- [ ] **Step 2: Run** — FAIL. **Step 3: Implement.** **Step 4: Run** — PASS.

- [ ] **Step 5: Implement the tool.** `AcEvoCalibrate --places places.json --out calibration.json <recording.csv>...` where `places.json` is `[ { "name": "Adenau market square", "lat": 50.38, "lon": 6.93 } ]` (the maintainer fills in lat/lon from OpenStreetMap for each planned marker). Marker rows are matched to places by exact name; unmatched markers and places are listed. Prints each point's residual, the RMS, the scale (warn if outside 0.98–1.02: game units may not be metres) and writes `calibration.json`. Exit code 1 with the message when fewer than 3 points match.

- [ ] **Step 6: Run** the tool on a synthetic recording + places file made by a test helper (or the owner's first real recording if it exists) — expect a calibration.json and a residual table.

- [ ] **Step 7: Commit** `"Calibration: similarity fit to UTM 32N"`.

- [ ] **Step 8: Owner session (after the gate passed).** Owner drives the marker route with the recorder; maintainer fills `places.json`; run the calibration; record the RMS and any marker with a residual > 10 m in `docs/findings/calibration.md`. Commit the recording, `places.json`, `calibration.json` and findings under `data/calibration/`.
