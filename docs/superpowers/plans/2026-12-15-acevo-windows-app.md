# AC EVO GPS — Plan 3: Windows app

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A WPF Windows app, `AcEvoGps.exe`, that shows the car live on the free-roam road map, finds addresses, towns, places and the Nordschleife, routes there with voice guidance, and serves the map and the car's position to other devices on port 31388.

**Architecture:** Start from the ETS2-ATS GPS Windows app (code-first WPF, one project), imported at a pinned commit, and strip out the truck and game-file parts. The map comes from the plan 2 package. The app installs the package in `%APPDATA%\ACEVO-GPS` and loads `acevomap.bin` through plan 2's `MapFileReader`, filling the ATS `MapData` arrays. It does not use a second binary parser. Telemetry comes from plan 1's `EvoSharedMemory`, converted to map coordinates with the package's calibration. The router, navigator, map view, trips and planner are reused, with these changes: route types are Fastest and Scenic, prompts name streets ("onto B 258"), the Nordschleife counts as a destination only, and the user can mark a road as not drivable in the game.

**Tech Stack:** C# / .NET 8 WPF (`net8.0-windows10.0.19041.0`), System.Speech 8.0.0 (already used), xUnit. No new NuGet packages.

**Spec:** `docs/superpowers/specs/2026-12-15-acevo-satnav-design.md`. **Source:** `johnevansau320/ETS2-ATS-GPS-Win` at commit `dff9e7cc66d9554291edc535861613564629f57a` (1.13.0), GPL-3.0, the owner's own code.

**Plan 3 of 5.** Branch `plan-3-windows-app` from `plan-2-map-data` (plans 1 and 2 are not merged yet). Plan 4 is the web app; it fills `web/`, which this plan already serves. Plan 5 covers Android, the installer, the icon and the release.

## Global Constraints

- **Project.**
  - Create `src/AcEvoGps.App`: WinExe, `net8.0-windows10.0.19041.0`, `SupportedOSPlatformVersion` 10.0.17763.0, `UseWPF`, nullable on.
  - AssemblyName `AcEvoGps`, RootNamespace and namespace `AcEvoGps.App` (rename every `namespace Ets2Gps`).
  - Product "AC EVO GPS", Version 0.3.0.
  - References `AcEvoGps.Map`, which in turn references `AcEvoGps.Telemetry`.
  - Tests go in `tests/AcEvoGps.App.Tests`, with the same TFM and `UseWPF`, referencing the App project.
- **Keep from ATS**, renamed and trimmed:
  - Program, MainWindow, MapControl, MapData, Router, Navigator, Navigation, Screens (trip page and settings only), Dialogs, Gfx, Services (AppSettings, Voice, SavedTrip, StopPoint)
  - TripFile, TripPlanner, TripShare, UpdateCheck, PoiIcons, BuiltInServer, the MotionFilter part of Telemetry.cs, `Units` from Game.cs
  - GlobalUsings
- **Drop from ATS:**
  - CommsMic, CruiseAssist, GameControls, GameDestination, GameGps, OverlayLauncher, PushToTalk, VoiceCommands, VoiceControl, SpeakingTurn/GpsPriority, CountryNames, MapAssets, `MapBuilder/`, `SiiDecrypt/`, the TruckSim `TelemetryClient`
  - JobInfo/SelectedJob/Detail, ElevationLog and the elevation chart, `Games`/`GameInfo`
  - Everything about jobs, cargo, companies, drop-offs, borders and country flags, fuel/rest/hill alerts, cruise control, the game's GPS, voice commands, the lane overlay, distance scale ("game units"), the Heavy route type
- **Settings.**
  - File `%APPDATA%\ACEVO-GPS\windows_app.json`.
  - Defaults: `ServerPort` 31388, `RouteMode` "FASTEST", `UnitSystem` "metric" (only "metric" and "imperial"), `VoiceOn` true, `CheckUpdates` true, `CheckMapUpdates` true.
  - The ATS window, opacity, topmost, voice name/rate, avoid and trips settings stay.
- **Coordinates.**
  - The app works in plan 2's map frame (x east, z south, metres).
  - Game → map: `CalibrationData.Transform.Apply(new Vec2(gameX, gameZ))` gives UTM 32N, then `MapFrame.FromUtm`.
  - Bearing as ATS: `Router.BearingOf(dx, dz) = atan2(dx, −dz)`, radians, 0 = north (−z), clockwise.
  - The ATS-shape `reportedHeadingDeg` / JSON `placement.heading` is SCS style: **a fraction of a turn, 0 = north, counter-clockwise** (`h = ((2π − bearing) mod 2π) / 2π`), so the ATS MotionFilter and the plan 4/5 clients read it unchanged.
- **Free roam** is `track == "Eifel"` and `trackConfiguration == "Freeroam"` (plan 1 finding; constants in `EvoLayout`).
- **Map data package:**
  - Installed into `%APPDATA%\ACEVO-GPS\mapdata\current\`.
  - Only `mapFileVersion` 11 is accepted.
  - Packages are published as GitHub release assets on `johnevansau320/ACEVO-GPS-Win`: tag `mapdata-<version>`, asset `acevo-mapdata-<version>.zip`. App releases use tags `v<x.y.z>`.
- **Calibration priority:** `%APPDATA%\ACEVO-GPS\calibration.user.json` (made in-app, Task 10), then the package's `calibration.json`, then none.
- **OSM attribution** "© OpenStreetMap contributors" is always visible on the map, bottom right.
- **Spoken and displayed text:** street names come from OSM: prefer `ref` (e.g. "B 258") over `name`. Roundabout exits count counter-clockwise (right-hand traffic).

## Review Focus

1. **The game is not running, is in a replay or menu, is not in free roam, or quits mid-route:**
   - Expected: the status line says so ("AC EVO not running", "Not in free roam", "Paused").
   - The route is kept, with no "Recalculating" or other prompts, and guidance resumes on return.
   - → Task 4 `Status_follows_game_state`; Task 8 `Guidance_gate_holds_while_not_driving`.
2. **No calibration yet** (the case for every user until the marker drive, and with a package that has none):
   - Map, search, planner and trips all work.
   - The car marker is hidden and the status says "No calibration".
   - Nothing crashes on NaN.
   - → Task 4 `Without_calibration_there_is_no_position`.
3. **A broken, foreign or newer package** (a truncated download, a zip without `acevomap.bin`, `mapFileVersion` 12):
   - The installed map stays as it was.
   - The user sees why.
   - → Task 3 `Install_rejects_bad_packages_and_keeps_current`.
4. **Real-world typing in search:**
   - "hauptstrasse 12 adenau", "Adenau, Hauptstr. 12", "Döttinger Hohe", "nurburg" must all find the right result.
   - A house number that isn't in the data falls back to the street.
   - → Task 6 `Search_matches_how_people_type`.
5. **Driving onto the Nordschleife or its pit area while a route is set:**
   - The status shows "On the Nordschleife".
   - There are no off-route or recalculation prompts.
   - Guidance resumes about 3 s after leaving.
   - → Task 7 `Raceway_detector_on_circuit_not_on_parallel_road`; Task 8 `Guidance_gate_holds_on_raceway_and_resumes`.

---

### Task 1: Import the ATS app and strip it to a free-roam satnav shell

**Files:**
- Create: `src/AcEvoGps.App/` (the kept ATS files, see Global Constraints), `src/AcEvoGps.App/AcEvoGps.App.csproj`, `tests/AcEvoGps.App.Tests/AcEvoGps.App.Tests.csproj`, `tests/AcEvoGps.App.Tests/SettingsTests.cs`
- Modify: `AcEvoGps.sln` (add both), `README.md` ("Windows app" section: run with `dotnet run --project src/AcEvoGps.App`)

**Interfaces:**
- Produces:
  - `AppSettings` with the Global Constraints defaults, plus `bool CheckMapUpdates`, `long LastMapCheckUtc`, `string SkippedMapVersion`, `bool DeveloperTools` (false), `bool ShowTraces` (true).
  - `AppSettings.Dir` = `%APPDATA%\ACEVO-GPS`.
  - `Units.Choice` ∈ {"metric", "imperial"}; `Units.Imperial => Choice == "imperial"`.
  - `TruckState` renamed `CarState`, keeping only `Connected, Paused, GameName, X, Y, Z, ReportedHeadingDeg, SpeedKmh, SpeedLimitKmh` and adding `CarStatus Status` and `bool HasPosition`.
  - `enum CarStatus { NotRunning, InMenus, NotFreeRoam, Paused, NoCalibration, Driving }`.
  - `UpdateCheck.Repo` = "johnevansau320/ACEVO-GPS-Win". The app's update check reads `/releases?per_page=30` instead of `/releases/latest` (a `mapdata-*` release can be GitHub's "latest") and takes the newest non-draft, non-prerelease `v<x.y.z>` tag; `UpdateCheck.FromJson(string releasesJson, Version current)` takes that list.
  - Trip files keep the ATS format; the note reads "AC EVO GPS trip file. Positions are map coordinates (metres on the map frame)."
  - The window starts with the title "AC EVO GPS", an empty map and the status "AC EVO not running".

- [ ] **Step 1: Import.**
  - Copy the kept files from the pinned ATS commit into `src/AcEvoGps.App` and rename the namespace.
  - Copy the ATS `.csproj` settings, with the web resource glob pointing at `..\..\web` and no `ApplicationIcon` (plan 5).
  - Delete the dropped parts.
  - Make it compile by removing call sites, menu entries, screens and settings rows of the dropped features. Do not stub them. `MapService` goes; the map loads through Task 3's `MapStore`. Until then, `MainWindow` starts with no map and says "No map data".
  - `Voice` loses the SpeakingTurn/GpsPriority hand-off and speaks directly.
  - The "Distances" setting rows go. `Navigator.DistScale` is removed and distances are real metres.
- [ ] **Step 2: Write the failing test** `Defaults_are_ac_evo_ones`:
  ```csharp
  var s = new AppSettings();
  Assert.Equal(31388, s.ServerPort); Assert.Equal("FASTEST", s.RouteMode); Assert.Equal("metric", s.UnitSystem);
  Assert.EndsWith(@"\ACEVO-GPS", AppSettings.Dir);
  Units.Choice = "metric"; Assert.False(Units.Imperial); Assert.Equal("300 m", Units.Short(300));
  ```
  and `Old_unit_choice_game_reads_as_metric`: loading a settings JSON with `"UnitSystem":"game"` gives "metric"; and `Update_check_ignores_mapdata_tags`: `UpdateCheck.FromJson` on a list of `mapdata-2026.12.15-1` (newest) and `v0.4.0` with current 0.3.0 gives 0.4.0; a list with only `mapdata-*` gives null.
- [ ] **Step 3: Run** `dotnet test tests/AcEvoGps.App.Tests` → FAIL (until Step 1 compiles and defaults are set), then fix → PASS.
- [ ] **Step 4: Smoke run.**
  - Run `dotnet run --project src/AcEvoGps.App` with the game closed.
  - Expected: the window opens and the status reads "AC EVO not running".
  - The menu has Search, Route, Trip, Settings, and nothing about jobs or cruise.
  - Close it.
- [ ] **Step 5: Commit** "App: ATS app imported and stripped to a free-roam shell".

### Task 2: MapData from an acevomap.bin

**Files:**
- Modify: `src/AcEvoGps.App/MapData.cs`
- Test: `tests/AcEvoGps.App.Tests/MapDataTests.cs` (builds a small map with plan 2's `OsmBuilder`-style helper; copy `tests/AcEvoGps.Map.Tests/OsmBuilder.cs` into the App tests with its namespace changed)

**Interfaces:**
- Consumes: `MapFileReader.Read(Stream) → MapContents` (plan 2, namespace `AcEvoGps.Map.MapFormat`).
- Produces:
  - `static MapData MapData.Load(string path)`, which reads through `MapFileReader`; the ATS byte parser is deleted.
  - `static MapData MapData.FromContents(MapContents c)`.
  - The ATS post-processing (ELen, EGrade from flag bits 1–2, Roundabouts from junctions, the QueryEdges grid, EPtStart/PtX/PtZ) moves into `void BuildIndexes()`, which both paths call.
  - New fields: `MapFrame Frame`, `string?[] EName`, `string?[] ERef`, `long[] EWayId`, `List<Address> Addresses`, `List<Place> Places`, `List<float[]> RacewayX, RacewayZ` (one array per line), `Place? Nordschleife`.
  - `Cities` from `Towns` (Id, Name, X = Pos.X, Z = Pos.Y).
  - `Pois` from places of kind Fuel (`Poi.Fuel`) and Parking (`Poi.Parking`).
  - `RoadLabels` from `MapContents.RoadLabels`.
  - `bool IsSpeedTagged(int e) => (EFlags[e] & 32) != 0`.
  - `string? RoadText(int e) => ERef[e] ?? EName[e]`.
  - The ATS lane, lift, area, border, company and drop fields stay empty.

- [ ] **Step 1: Write the failing tests.**
  - **`Loads_an_acevomap_written_by_the_map_library`:** a 5-node crossing with `name`/`ref`/`maxspeed=30`, a roundabout, a town, an address, a fuel node, a raceway and the Nordschleife node. Write it with `MapFileWriter`, then `MapData.Load` it. Assert: `EdgeCount`; `Cities[0].Name == "Adenau"`; `RoadText(e) == "B 257"` for the ref'd edge and the plain name for another; `IsSpeedTagged` and `ESpeed[e] == 30` on the tagged edge; `Roundabouts.Count == 1`; `Pois.Single().Type == Poi.Fuel`; `Nordschleife!.Name` is the entry's; `RacewayX.Count == 1`; `ELen[e]` within 0.5 m of the polyline length; `QueryEdges` near the crossing returns its 4 edges.
  - **`Rejects_an_ats_map_file`:** an ETSM file with version 10 → `InvalidDataException`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "App: MapData reads acevomap.bin".

### Task 3: Map data package store and map updates

**Files:**
- Create: `src/AcEvoGps.App/MapStore.cs`, `src/AcEvoGps.App/MapUpdate.cs`
- Modify: `MainWindow`/`Navigation` (load at start), `Screens.cs` (settings: "Map data" row with version, OSM date, Install from file…, Check now), `Program.cs` (`--mapdata <zip>` installs and starts)
- Test: `tests/AcEvoGps.App.Tests/MapStoreTests.cs`

**Interfaces:**
- Consumes: `MapPackage.Create` (to make test packages), `MapFileReader`, `CalibrationFile.Load`.
- Produces:
  - `sealed record PackageVersion(DateOnly Date, int N) : IComparable<PackageVersion>`, with `static bool TryParse(string s, out PackageVersion v)` for "2026.12.15-1" and `ToString()`.
  - `sealed record InstalledMap(PackageVersion Version, string Dir, string MapPath, CalibrationData? Calibration, bool ProvisionalArea, DateTimeOffset? OsmTimestamp)`.
  - `sealed class MapStore(string root)`, root `AppSettings.Dir`:
    - `InstalledMap? Current()`
    - `InstalledMap Install(string zipPath)`. It validates: zip readable, `manifest.json` with `mapFileVersion == 11` and a parseable `packageVersion`, `acevomap.bin` readable by `MapFileReader`, and `calibration.json` loadable if present. It then extracts to `mapdata\<version>.tmp` and swaps with `current` (old → `mapdata\previous`, deleted after). On any failure it throws `InvalidDataException` with a user-readable message and leaves `current` untouched.
    - `InstalledMap? InstallBundledIfNewer(string exeDir)`: the newest `exeDir\mapdata\acevo-mapdata-*.zip`, if newer than `Current()`.
    - `CalibrationData? ActiveCalibration()`: `calibration.user.json`, else the package's.
  - `sealed record MapRelease(PackageVersion Version, string Tag, string AssetUrl, long Bytes)`.
  - `static class MapUpdate`:
    - `MapRelease? Newest(string releasesJson)`: GitHub `/releases` JSON; tags `mapdata-*` with an asset `acevo-mapdata-<v>.zip`; skips drafts and prereleases.
    - `Task<MapRelease?> CheckAsync(CancellationToken)`: `https://api.github.com/repos/johnevansau320/ACEVO-GPS-Win/releases?per_page=30`, same User-Agent as UpdateCheck.
    - `Task<string> DownloadAsync(MapRelease, IProgress<double>, CancellationToken)`: downloads to `%TEMP%`, returns the path.
  - At most once a day (`LastMapCheckUtc`) when `CheckMapUpdates` is on: a toast "New map data <v> — Settings to install". Installing is the user's choice, never automatic. `SkippedMapVersion` works as `SkippedVersion` does.

- [ ] **Step 1: Write the failing tests:**
  - `Install_and_read_back`: version, map path exists, `ProvisionalArea` true, `Calibration` null.
  - `Newer_install_replaces_current_and_leaves_no_temp_dirs`.
  - `Install_rejects_bad_packages_and_keeps_current`: (a) a truncated zip, (b) no `acevomap.bin`, (c) a manifest with `mapFileVersion` 12, (d) garbage `calibration.json`. Each throws `InvalidDataException`, and afterwards `Current().Version` is still the good one.
  - `Bundled_package_installs_only_if_newer`.
  - `User_calibration_wins_over_package`.
  - `PackageVersion_orders_by_date_then_n`: "2026.12.15-2" > "2026.12.15-1" > "2026.11.30-9"; "x", "2026.13.01-1" and "2026.12.15" fail TryParse.
  - `Newest_picks_highest_mapdata_release`: a JSON fixture with `v0.3.0`, `mapdata-2026.12.15-1`, `mapdata-2027.01.10-1` (prerelease), and `mapdata-2026.12.20-1` missing its asset → 2026.12.15-1.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement**, and wire it in.
  - At start: `InstallBundledIfNewer`, then `Current()`, then `MapData.Load(MapPath)`.
  - With no map, the status says "No map data — Settings > Map data > Install from file".
  - "Install from file" opens a file dialog filtered to `acevo-mapdata-*.zip`, installs, and reloads map, router and navigator. A failure shows the message and keeps the loaded map.
- [ ] **Step 4: Run** → PASS.
  - Manual check: `dotnet run --project src/AcEvoGps.App -- --mapdata out/acevo-mapdata-2026.12.15-1.zip`.
  - Expected: the Eifel roads are drawn, and the status says "AC EVO not running".
- [ ] **Step 5: Commit** "App: map data package store and map updates".

### Task 4: Car position from AC EVO

**Files:**
- Create: `src/AcEvoGps.App/CarTelemetry.cs`
- Modify: `Telemetry.cs` (keeps `CarState`, `MotionFilter`), `MainWindow.cs`/`Navigation.cs` (`OnCar` replaces `OnTruck`)
- Test: `tests/AcEvoGps.App.Tests/CarTelemetryTests.cs`

**Interfaces:**
- Consumes: `EvoSharedMemory` (ctor `(Func<bool>? isGameRunning = null)`, `TryOpen()`, `TryRead(out EvoSnapshot)`), `EvoSnapshot`, `EvoStatus`, `EvoLayout.FreeRoamTrack/FreeRoamConfiguration`, `Similarity2D.Apply`, `MapFrame.FromUtm`. Read the exact members in `src/AcEvoGps.Telemetry`.
- Produces:
  - `static CarState CarTelemetry.Convert(EvoSnapshot? snap, CalibrationData? cal, MapFrame frame)`:
    - `snap` null → `NotRunning`.
    - graphics status Off or Replay → `InMenus`.
    - track or configuration not free roam → `NotFreeRoam`.
    - Pause → `Paused`, with the position still filled when possible.
    - `cal` null → `NoCalibration` with `HasPosition` false and X, Z = 0.
    - otherwise `Driving` with `HasPosition` true.
    - Heading: transform the game point and the game point plus 1 m along the game heading (`dir = (−sin h, cos h)` in game X, Z, per the plan 1 finding `heading = atan2(−vx, vz)`). Take the map bearing of the difference, then convert it to the SCS fraction (Global Constraints).
    - `SpeedKmh` from the snapshot. `GameName` = "ACEVO".
  - `sealed class CarTelemetrySource : IDisposable` with `event Action<CarState> State`, `Start()` polling at 20 Hz on a background thread (opening shared memory once a second while it is closed), and a `Func<(CalibrationData?, MapFrame)>` set at start and after a map or calibration change.
  - Status text: "AC EVO not running", "In the menus" (InMenus), "Not in free roam", "Paused", "No calibration — position unknown", and while driving the ATS place text.

- [ ] **Step 1: Write the failing tests** with a hand-made calibration (scale 1, rotation 90°, translation to the frame origin) and a fixed `MapFrame`:
  - `Driving_maps_position_through_calibration`: the expected map x, z computed by hand within 0.01 m.
  - `Heading_follows_calibration_rotation`: game heading 0 (driving +Z) with a 90° rotation gives the map bearing implied by the transform, as a fraction within 0.002.
  - `Status_follows_game_state`: a theory over (null → NotRunning, Off → InMenus, Replay → InMenus, Live with track "Spa" → NotFreeRoam, Pause in free roam → Paused, Live in free roam → Driving).
  - `Without_calibration_there_is_no_position`: `HasPosition` false, X and Z are 0, no NaN anywhere.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement**, and wire it in.
  - `OnCar` updates the status line.
  - `mapView.HasFix = s.HasPosition`.
  - The ATS chain (motion filter, trip tracking, place text, NavTick) runs only while `Status == Driving`.
- [ ] **Step 4: Run** → PASS. **Step 5: Commit** "App: car position from AC EVO shared memory".

### Task 5: Routing changes: Fastest/Scenic, not-drivable ways, speed limits

**Files:**
- Modify: `Router.cs`, `Navigation.cs` (route-type menu, avoid menu, speed-limit sign)
- Create: `src/AcEvoGps.App/UserNotDrivable.cs`
- Test: `tests/AcEvoGps.App.Tests/RoutingTests.cs`

**Interfaces:**
- Produces:
  - `RouteMode.Fastest` (factors 1,1,1,1) and `RouteMode.Scenic` (key "SCENIC", label "Scenic", short "Scenic", the ATS Tourist factors {0.8, 0.8, 1.6, 2.8}, help "Prefers small roads").
  - `RouteMode.All = { Fastest, Scenic }`; `ByKey` falls back to Fastest.
  - `Router.SetBlockedWays(IEnumerable<long> wayIds)`: edges whose `EWayId` is in the set are never used. This is applied with `SetAvoid` costs and rebuilds costs.
  - `int Router.SpeedLimitAt(float x, float z, float headingRad)`: the snapped edge's `ESpeed` when `IsSpeedTagged` and the snap is within 20 m, else 0.
  - `sealed class UserNotDrivable(string path)`, at `%APPDATA%\ACEVO-GPS\not-drivable.user.json`, in the same JSON shape as `data/not-drivable.json`:
    - `IReadOnlyList<NotDrivable.Entry> Entries`
    - `void Add(long wayId, double lat, double lon, string note)`, which does nothing if already present
    - `bool Remove(long wayId)`
    - `void Export(string path)`
    - `HashSet<long> WayIds`
  - The right-click menu gains "Not drivable in the game", next to the ATS "Avoid road here". It adds the snapped edge's way (lat/lon via `Frame.ToLatLon` of the click), blocks it, re-routes, and says "Marked as not drivable".
  - Settings gains "Not drivable roads: <n> — Export…, Clear".

- [ ] **Step 1: Write the failing tests:**
  - `Scenic_prefers_minor_roads`: two parallel routes, a primary and a slightly longer residential one. Fastest takes the primary; Scenic takes the residential.
  - `Blocked_way_is_never_routed`: block the only short way, so the route goes around; block a bridge with no detour, so `Route` returns null.
  - `Speed_limit_only_where_tagged`: 30 on a tagged edge, 0 on an untagged one, 0 when 40 m away.
  - `User_list_round_trips_and_ignores_duplicates`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.**
  - Load the user list after each map load and call `SetBlockedWays`.
  - The speed-limit sign uses `SpeedLimitAt` with `motion.X/Z/Bearing`.
- [ ] **Step 4: Run** → PASS. **Step 5: Commit** "App: Fastest/Scenic, not drivable roads, speed limits".

### Task 6: Destination search

**Files:**
- Create: `src/AcEvoGps.App/PlaceSearch.cs`
- Modify: `Dialogs.cs` (`Dlg.Search` takes `PlaceSearch` and shows hits), `Navigation.cs` / `TripPlanner.cs` (both search callers), `MainWindow.cs` (a "Nordschleife" button next to Search)
- Test: `tests/AcEvoGps.App.Tests/PlaceSearchTests.cs`

**Interfaces:**
- Produces:
  - `enum HitKind { Address, Street, Town, Place, Nordschleife }`.
  - `sealed record SearchHit(HitKind Kind, string Title, string Subtitle, float X, float Z)`. Title is e.g. "Hauptstraße 12"; Subtitle is e.g. "53518 Adenau" or "Street in Adenau" or "Fuel".
  - `sealed class PlaceSearch(MapData map)` with `IReadOnlyList<SearchHit> Find(string query, int max = 30)`. The empty query → the Nordschleife, then the towns A–Z.
  - Streets are built once: edges grouped by (`EName`, nearest town), with the position at the middle of the longest edge. The Nordschleife place is also found by "nordschleife", "ring", "nurburgring" and "touristenfahrten".
  - The picked hit goes to the ATS destination path (`StopPoint { X, Z, Name = Title }`), which routes to the nearest road point.
- **Matching** (the spec leaves the method to the builder):
  1. Normalize both sides: `City.Normalize`, then ß→ss, ä/ö/ü (already a/o/u after the accent fold) and "ae/oe/ue"→a/o/u.
  2. "str." and "str" → "strasse".
  3. Split on spaces and commas.
  4. Tokens of digits plus an optional letter are house numbers.
  5. The other tokens must each be a prefix of some word of the candidate's `name + town (+ postcode)`.
  6. Score: exact word match 3, prefix 1. Kind order is Nordschleife > Town > Address with an exact number > Street > Place, and a shorter title wins ties.
  7. An address query whose number is missing returns the street hit first.

- [ ] **Step 1: Write the failing test** `Search_matches_how_people_type`, a theory on a small map with Adenau (Hauptstraße 12, 12a, 14; postcode 53518), Nürburg, Döttinger Höhe and a fuel place "Aral":
  - "Hauptstraße 12, Adenau", "adenau hauptstrasse 12", "hauptstr 12 adenau" and "Adenau, Hauptstr. 12" → first hit is the address "Hauptstraße 12".
  - "hauptstrasse 99 adenau" → first hit is the Street "Hauptstraße", subtitle "Street in Adenau".
  - "nurburg" → Town "Nürburg". "Dottinger Hohe" and "doettinger" → "Döttinger Höhe".
  - "ring" → the Nordschleife first. "aral" → Place.
  - "" → Nordschleife, then towns sorted.
  - "zzz" → empty.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement**, and make the dialog list `Title — Subtitle`. The "Nordschleife" button routes straight to `map.Nordschleife`.
- [ ] **Step 4: Run** → PASS. **Step 5: Commit** "App: address, street, town and place search".

### Task 7: Guidance text, the Nordschleife, quiet at parking speed

**Files:**
- Modify: `Navigator.cs`
- Create: `src/AcEvoGps.App/RacewayDetector.cs`
- Test: `tests/AcEvoGps.App.Tests/GuidanceTests.cs`

**Interfaces:**
- Produces:
  - `Maneuver.Onto` (string?): `map.RoadText` of the first edge after the maneuver when it differs from the road before it. Null otherwise.
  - `Navigator.Phrase` and the turn bar insert " onto <Onto>" after the instruction, before " towards <town>": "In 300 metres, turn left onto B 258 towards Adenau".
  - Roundabout direction always counter-clockwise: drop `LeftHandTraffic` and `CountryAt`.
  - Speech is null while speed < 2.5 m/s on an edge with `ESpeed ≤ 20` (service roads and living streets). Stage memory still advances, so the prompt is not replayed when moving again.
  - `sealed class RacewayDetector(MapData map, Router router)` with `bool OnRaceway(float x, float z)`: true when within 12 m of a raceway line and more than 12 m from any routable edge (`Router.SnapTo` with radius 12 returns null).

- [ ] **Step 1: Write the failing tests:**
  - `Turn_prompt_names_the_road`: a T junction from an unnamed road onto ref "B 258", with town "Adenau" beyond. The first prompt string contains "turn left onto B 258 towards Adenau".
  - `No_onto_when_the_road_keeps_its_name`.
  - `Roundabout_exit_counts_counter_clockwise`: a 4-arm ring from the plan 2 test layout; turning "right" is the 1st exit.
  - `Quiet_at_parking_speed_on_service_road`.
  - `Raceway_detector_on_circuit_not_on_parallel_road`: a raceway 30 m from a parallel road. On the raceway line → true; on the road → false; on the raceway where it crosses within 12 m of a road → false.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "App: road names in prompts, Nordschleife detection, quiet when parking".

### Task 8: Guidance gate and the main window wiring

**Files:**
- Create: `src/AcEvoGps.App/GuidanceGate.cs`
- Modify: `Navigation.cs` (`NavTick` asks the gate), `MapControl.cs` (raceway lines drawn under roads in a distinct red-white dash; attribution text; hide the car marker when `!HasFix`), `MainWindow.cs` (status texts; title "AC EVO GPS"; footer "© OpenStreetMap contributors"; a "Provisional map area" note in Settings when `ProvisionalArea`)
- Test: `tests/AcEvoGps.App.Tests/GuidanceGateTests.cs`

**Interfaces:**
- Consumes: `CarStatus` (Task 4), `RacewayDetector` (Task 7).
- Produces: `sealed class GuidanceGate`:
  - `GateState Update(CarStatus status, bool onRaceway, long nowMs)`, with `enum GateState { Guide, Hold, OnRaceway }`.
  - Hold while status ≠ Driving (NotRunning, InMenus, NotFreeRoam, Paused, NoCalibration).
  - OnRaceway while on the raceway, and until 3000 ms after leaving it.
  - Guide otherwise.
  - In Hold and OnRaceway, `NavTick` does not call `Navigator.Update`, so there is no off-route counting and no speech. The route stays.
  - OnRaceway sets the status to "On the Nordschleife".

- [ ] **Step 1: Write the failing tests:**
  - `Guidance_gate_holds_while_not_driving`: NotRunning, InMenus, NotFreeRoam, Paused and NoCalibration → Hold; Driving → Guide.
  - `Guidance_gate_holds_on_raceway_and_resumes`: on at t=0 → OnRaceway; off at t=1000 → OnRaceway; off at t=4100 → Guide.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement**, and wire it in. **Step 4: Run** → PASS.
- [ ] **Step 5: Manual run with the real map.**
  - Search "Hauptstraße 12, Adenau", and route there from the trip planner start "Nürburg".
  - Expected:
    - The route is drawn.
    - Maneuver texts name roads.
    - The raceway is drawn, and no route runs along it.
    - The attribution is visible.
    - Switching Fastest/Scenic changes the route or keeps it with a toast.
- [ ] **Step 6: Commit** "App: guidance gate, raceways and attribution on the map".

### Task 9: Built-in server on 31388

**Files:**
- Modify: `src/AcEvoGps.App/BuiltInServer.cs`
- Create: `src/AcEvoGps.App/TelemetryJson.cs`
- Test: `tests/AcEvoGps.App.Tests/ServerTests.cs`

**Interfaces:**
- Produces:
  - `static string TelemetryJson.From(CarState s)`:
    ```json
    { "game": { "connected": bool, "paused": bool, "gameName": "ACEVO", "status": "driving|notRunning|inMenus|notFreeRoam|paused|noCalibration" },
      "truck": { "placement": { "x": f, "y": 0, "z": f, "heading": fractionCCW }, "speed": kmh },
      "navigation": { "speedLimit": kmh } }
    ```
    `connected` is true only when `HasPosition`. These are the fields the ATS clients read; plans 4 and 5 read `status`.
  - `BuiltInServer(AppSettings cfg, Func<CarState?> car, Func<InstalledMap?> map, Action<string> say, Func<string?> updateJson)`.
  - Endpoints:
    - `/info`: `{ name: "acevo-gps", game: "acevo", port, mapVersion, osmTimestamp, bytes }`
    - `/map.bin`: the installed `acevomap.bin`, 404 "no map data" if none
    - `/api/telemetry`: `TelemetryJson.From`, 503 `{ "error": "no data" }` before the first state
    - `/say`: unchanged
    - `/update`: unchanged
    - `/` and the embedded web files: unchanged; plan 4 fills `web/`
  - Removed: `/assets.bin`, `/drops.json`, `/gamegps`, `/cruise`, `/lanes`, and the TruckSim proxy.
  - A busy port gives the message "Port 31388 is in use (is another AC EVO GPS running?)".

- [ ] **Step 1: Write the failing tests:**
  - `Telemetry_json_has_the_ats_fields`: parse the string; check `truck.placement.heading` for bearing 90° (east) is 0.75, and `game.status` is "driving".
  - `Server_serves_info_map_and_telemetry`: start on a free port (from a `TcpListener` on port 0) with a temp installed map. `GET /info` → name "acevo-gps"; `/map.bin` bytes equal the file; `/api/telemetry` → 200 with x and z.
  - `Server_without_map_answers_404`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "App: built-in server for phones and browsers".

### Task 10: Developer tools: record drive, driven traces, calibration points

**Files:**
- Create: `src/AcEvoGps.App/DriveRecorder.cs`, `src/AcEvoGps.App/CalibrationPoints.cs`
- Modify: `Screens.cs` (Settings > Developer tools: on/off, Record drive, Show driven traces), `Navigation.cs` (right-click "Calibration point here" while developer tools are on and the game is in free roam), `MapControl.cs` (traces drawn as a faint 2 px line)
- Test: `tests/AcEvoGps.App.Tests/DeveloperToolsTests.cs`

**Interfaces:**
- Consumes: `RecordingWriter`, `RecordingReader` (plan 1, game coordinates), `SimilarityFit.Fit(IReadOnlyList<(string Name, Vec2 Game, Vec2 Map)>)` (Map = UTM there), `CalibrationFile.Save(path, fit, points, smVersion, gameVersion)`.
- Produces:
  - `sealed class DriveRecorder(string dir)` (`%APPDATA%\ACEVO-GPS\recordings`):
    - `void Start()`, which opens `drive-<yyyyMMdd-HHmmss>.csv`.
    - `void Add(EvoSnapshot s, long utcMs)`: only while in free roam, at most 5 Hz, skipping repeats with no movement.
    - `void Stop()`.
    - `IReadOnlyList<IReadOnlyList<(float X, float Z)>> LoadTraces(CalibrationData cal, MapFrame frame)`: all recordings converted to map coordinates, one line per file, split where samples are more than 5 s or 50 m apart.
  - `sealed class CalibrationPoints(string dir)`:
    - `points-user.json` holds a list of `{ name, game [x, z], lat, lon }`.
    - `void Add(string name, Vec2 game, double lat, double lon)`.
    - `int Count`.
    - `FitResult? Refit(string smVersion, string gameVersion)`: with at least 3 points, writes `calibration.user.json` via `CalibrationFile.Save` and returns the fit; else null.
  - The app then reloads calibration via `MapStore.ActiveCalibration()` and shows "Calibration: <n> points, RMS <x> m".
  - "Calibration point here": the game position is the current snapshot; the map point is the right-click point → `Frame.ToLatLon`.

- [ ] **Step 1: Write the failing tests:**
  - `Recorder_skips_non_free_roam_and_throttles`.
  - `Traces_split_at_gaps`.
  - `Three_points_refit_and_override_package_calibration`: the points come from a known similarity. The fit reproduces it within 0.01 m and 0.001 rad, and `MapStore.ActiveCalibration()` now returns the user file.
  - `Two_points_do_not_refit`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement**, and wire it in. **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "App: record drive, driven traces, in-app calibration points".

### Task 11: In-game check with the owner

**Files:**
- Create: `docs/findings/windows-app-drive.md`

- [ ] **Step 1: Calibration.**
  - If plan 1's marker drive has been done, install a package that carries its `calibration.json`.
  - Otherwise the owner adds 3–4 "Calibration point here" points at well-known spots: the Adenau church, the Nürburg castle car park, the Döttinger Höhe entry and a junction in Quiddelbach.
  - Record the RMS.
- [ ] **Step 2: The owner drives,** with the app on a second screen and the phone or browser on `http://<pc>:31388/info` to confirm the server answers. Check list:
  - Status changes: game closed → menus → free roam.
  - The car marker stays on the road within a lane width while driving, and the heading-up map turns correctly.
  - Search "Hauptstraße, Adenau" → route → voice prompts with road names, the turn bar and the then-turn box.
  - Leave the route on purpose → "Recalculating" once, then a new route.
  - Nordschleife button → route ends at the Touristenfahrten entry; on the circuit the status reads "On the Nordschleife" with no prompts.
  - "Not drivable in the game" on a road that is gated in the game → the route avoids it.
  - The speed-limit sign shows only where tagged.
- [ ] **Step 3: Record results** (calibration RMS, typical marker offset, problems found, roads that differ from OSM) in `docs/findings/windows-app-drive.md`. Problems that need code go into the ledger for the final review's fix pass.
- [ ] **Step 4: Commit** "Findings: first drive with the Windows app".
