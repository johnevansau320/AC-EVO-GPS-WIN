# AC EVO GPS — Plan 5: Android app, icon, installer and release

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship AC EVO GPS. Build the Android app for a phone or tablet beside the gaming PC, give all three apps their own icon, build a per-user Windows installer, and prepare both GitHub releases up to the point where the owner says "publish".

**Architecture:**
- **The Android app** lives in a new repo `ACEVO-GPS`:
  - Start from the ETS2-ATS GPS Android app (Kotlin, plain Android framework, no third-party libraries) at a pinned commit, and strip the truck parts.
  - Port to Kotlin what plans 3 and 4 added, in the same order as plan 4:
    - reading `acevomap.bin` v11
    - the AC EVO telemetry and status
    - Fastest/Scenic routing with not-drivable roads and speed limits
    - place search
    - road names, OSM junctions and roundabouts, and quiet at parking speed
    - the Nordschleife detector and guidance gate
    - raceway drawing, shields and the attribution
    - the `acevogps-trip` format
  - The plan-4 review fixes come along, so the Android app starts without the flaws the web app had.
- **Parity.** The repo carries a copy of `web/`, and with it `web/test/fixture/` (the C#-written fixture map and its expected results). The Kotlin unit tests read that fixture and must reproduce the C# results exactly, as the JS tests do.
- **The Windows side** (this repo) gets:
  - the two plan-4 fixes that also apply to the C# app
  - the icon (one script draws it for all three apps)
  - the Inno Setup per-user installer, with the current map package bundled
  - the release README
- **Publishing** (creating the GitHub repo, pushing, tagging, uploading) is the last step and runs only on the owner's word.

**Tech Stack:**
- **Android:** Kotlin 1.9.24, Android Gradle Plugin 8.5.2, compileSdk/targetSdk 34, minSdk 24, JDK 17, Gradle 8.9 (installed at `%LOCALAPPDATA%\Programs\Gradle\gradle-8.9`). Unit tests use JUnit 4.13.2 and `org.json:json:20231013` on the JVM. An Android emulator (AVD `clustertab`) is used for the manual checks.
- **Windows:** .NET 8, xUnit, PowerShell 5.1 with System.Drawing (icon), Inno Setup 6 (`%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`).

**Spec:** `docs/superpowers/specs/2026-12-15-acevo-satnav-design.md`.

**Source:** `johnevansau320/ETS2-ATS-GPS` at commit `7b94a3bea6d0c6a2ee6bcc2113395fb54c9b36ea` (Android 1.14.1), folder `android/`. It is GPL-3.0 and the owner's own code. The installer and icon scripts follow `johnevansau320/ETS2-ATS-GPS-Win` at `dff9e7cc66d9554291edc535861613564629f57a` (`installer/Ets2Gps.iss`, `build.ps1`, `build-installer.ps1`, `make_icon.ps1`).

**Plan 5 of 5.**
- **Branches:**
  - ACEVO-GPS-Win: branch `plan-5-release` from `plan-4-web-app` (plans 1–4 are not merged yet).
  - The new repo: `git init -b main` with `main` left unborn, and all work on branch `plan-5-android`.
- **Still open from earlier plans:** plan 3's Task 11 (the owner's in-game drive), the calibration, and the playable-area outline. They are release gates (Task 13). No other task depends on them.

## Global Constraints

- **Repos and paths.**
  - The Android repo is `C:\Users\User\ACEVO-GPS`, a sibling of `C:\Users\User\ACEVO-GPS-Win`.
  - Layout: `android/` (Gradle project), `web/` (copy), `sync-web.ps1`, `.github/workflows/android.yml`, `README.md`, `LICENSE` (GPL-3.0, copied from ACEVO-GPS-Win).
  - The git identity is repo-local and the same as ACEVO-GPS-Win's: `user.name` "John Evans" and its GitHub noreply `user.email`, copied with `git config` from the other repo. It never appears in files.
- **Never push, merge, create a GitHub repo, tag or release** without the owner's explicit go-ahead in chat. Commit only on the plan branches.
- **Android identity.**
  - `namespace` and `applicationId` `com.acevogps`; Kotlin package `com.acevogps`; launcher label "AC EVO GPS"; `rootProject.name` "AC EVO GPS".
  - SharedPreferences file `acevogps`; map file `filesDir/acevomap.bin`.
  - `versionName` "1.0.0", `versionCode` 10000.
- **Dependencies.** No third-party libraries: plain Android framework only, as in ATS. Tests add only JUnit and org.json.
- **Talking to the PC.**
  - Only `http://<pc>:31388`. `<pc>` is the address typed in Settings, cleaned by `cleanHost` (keeps the host name or IP only). On the emulator it is `10.0.2.2`.
  - Endpoints (served by `BuiltInServer`):
    - `/info`, JSON with `mapVersion`
    - `/map.bin`, zlib then ETSM v11
    - `/api/telemetry`, a 503 means AC EVO is not running
    - `/say?text=`, "Speak on the PC"
  - No other hosts, apart from the update check (`api.github.com`, the same generic User-Agent as ATS, no user data).
  - Keep `usesCleartextTraffic="true"`, the `INTERNET`, `ACCESS_NETWORK_STATE` and `WAKE_LOCK` permissions, and the `TTS_SERVICE` query.
- **Telemetry JSON, map frame, bearings and heading** are exactly as in plan 4's Global Constraints:
  - `TelemetryJson.cs` defines the JSON.
  - The map frame is x east, z south. Bearing is `atan2(dx, −dz)`.
  - `heading` is a fraction of a turn, counter-clockwise.
- **Status and toast texts.** Word for word those of `MainWindow.StatusText` / `NoPositionText` and `web/telemetry.js`, plus "On the Nordschleife" from the gate.
- **Map file.**
  - Only version 11 is accepted.
  - Any other version shows "This map file is version N; this app reads version 11. Update the Windows app and download the map again."
  - A 404 from `/map.bin` shows "No map is installed in AC EVO GPS on the PC yet".
- **Parity constants** (the same as C# and JS; the C# class is the reference when in doubt):
  - **Route modes:** Fastest `[1,1,1,1]`; Scenic `[0.8,0.8,1.6,2.8]` ("Prefers small roads").
  - **Router:** speed limit only from a tagged edge within 20 m; `maxSpeedMps` in the A* estimate.
  - **Navigator:**
    - off route after 45 m for 2000 ms
    - quiet below 2.5 m/s on an edge with speed ≤ 20 km/h
    - roundabout exits counted counter-clockwise
    - " onto X" in prompts and the turn bar
  - **RacewayDetector:** `NearM` 12, `RoadMarginM` 2. **GuidanceGate:** grace 3000 ms.
  - **Trip files:**
    - format `acevogps-trip`, version 1, extension `.acevotrip` (also read `.json`)
    - modes `FASTEST`/`SCENIC`, default `FASTEST`
    - at most 200 trips, 50 stops, 1,000,000 characters; names at most 80 characters
  - **Not-drivable export:** `[{wayId, lat, lon, note}]`, the shape of `data/not-drivable.json`.
- **Menus.**
  - Left menu: Trip, Search, Nordschleife, Stops, Trips, Plan, route mode (Fastest/Scenic), Voice, POI, Stop, ⚙.
  - Map long-press: Navigate here, Add waypoint, Avoid road, Not drivable in the game.
  - Settings:
    - PC address + "Save + download map"
    - units (metric/imperial)
    - voice on the device / on the PC / both
    - update check
    - "Not drivable roads" (count, Export… via the Android share sheet, Clear)
    - an "About" line with the attribution
- **Attribution.** "© OpenStreetMap contributors" on the map in all three apps, in About/Settings, and in both READMEs with the ODbL link `https://www.openstreetmap.org/copyright`.
- **Branding.**
  - The icon is our own drawing: no AC EVO, Kunos, 505 Games, Nürburgring or ADAC logos or artwork.
  - Both READMEs say the project is unofficial and not affiliated with or endorsed by Kunos Simulazioni, 505 Games or the Nürburgring.
- **Commit messages** end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **Never fake in-game results.** Anything that needs the game is the owner's to do. Emulator checks run against the Windows app started with `--mapdata out/acevo-mapdata-2026.12.15-1.zip`.
- **Test commands.**
  - Android, run from `C:\Users\User\ACEVO-GPS`: `gradle -p android testDebugUnitTest --console=plain`; one class with `--tests com.acevogps.<Class>`. Passing output ends with `BUILD SUCCESSFUL`.
  - Windows: `dotnet test` (now Map 79, Telemetry 28, App 98) and `node --test "web/test/*.test.mjs"` (now 47).

## Review Focus

1. **The PC address typed as a URL, or the PC not reachable.** "http://192.168.1.5:31388/" must work like "192.168.1.5". A wrong address, a sleeping PC or a dropped Wi-Fi gives a status line, never a crash, and polling recovers when the PC is back. → Task 3, `TelemetryTest.cleansTypedAddresses` and `TelemetryTest.unreachablePcGivesAStatusNotAnException`.
2. **A map download that is cut off, refused or wrong.** A half-downloaded file, a 404 or a non-ETSM body never replaces the map that works. The old map stays loaded and the message says why. → Task 9, `MapFileStoreTest.truncatedDownloadKeepsTheOldMap` and `MapFileStoreTest.notFoundGivesTheNoMapMessage`.
3. **Stored lists that are corrupt or from an older build.** A damaged not-drivable list, trip list or settings value reads as empty or default, and the app still starts. → Task 4, `NotDrivableTest.corruptStoredListReadsAsEmpty`; Task 10, `TripFileTest.corruptStoredTripsReadAsEmpty`.
4. **Trip files from somewhere else.** An ATS `.ets2trip`, an unknown mode, a file over the limits or a name over 80 characters gives a clear message or a clamped value, never a crash or a silent half-import. → Task 10, `TripFileTest.rejectsAnAtsTripFile`, `unknownModeReadsAsFastest`, `oversizedFileIsRejected`.
5. **The PC installing a newer map during a drive.** The phone notices within 60 s, loads it, and takes an active route on to the same destination. A route started while the new map is loading is not lost. → Task 9, `MapWatchTest.newVersionDuringARouteReroutesAfterLoading`.

---

### Task 1: The Android repo, imported and stripped

**Files:**
- Create: `C:\Users\User\ACEVO-GPS\` — `android/` (from ATS `android/` at the pinned commit), `web/` (copy of ACEVO-GPS-Win `web/`, including `web/test/`), `sync-web.ps1`, `.github/workflows/android.yml`, `LICENSE`, `.gitignore` (`android/.gradle/`, `android/build/`, `android/app/build/`, `android/local.properties`, `*.apk`)
- Move: `android/app/src/{main,test}/java/com/ets2gps/` → `.../com/acevogps/`
- Delete: `CountryNames.kt`, `Elevation.kt`, `MapAssets.kt`, `SvgPath.kt`, `GradientTest.kt`, `MapExtrasTest.kt`, `FixTextTest.kt`, `RouteTest.kt`, `GuidanceTest.kt`, `PlanTest.kt` (each of the last three is rewritten against the fixture in a later task)
- Create: `android/app/src/test/java/com/acevogps/Fixture.kt`, `FixtureTest.kt`

**Interfaces:**
- Produces:
  - `object Fixture { val dir: File; fun expect(): JSONObject; fun mapFile(): File; fun tripText(): String }`. `dir` is `File("../../web/test/fixture")`, because Gradle runs unit tests in `android/app`. `mapFile()` is `sample.acevomap.bin`.
  - `sync-web.ps1 [-Check]`. It copies `..\ACEVO-GPS-Win\web\*` into `web\`, mirroring it (deleting extra files). With `-Check` it copies nothing, lists the differing files, and exits 1 if any differ.

- [ ] **Step 1: Create the repo.** `git init -b main`, `git switch -c plan-5-android`, then copy the git identity from ACEVO-GPS-Win into the local config. Copy ATS `android/` from the scratchpad clone `ats-android` (checked at `7b94a3b`), and write `local.properties` with the SDK path (ignored).
- [ ] **Step 2: Rename and strip.**
  - Rename the package, namespace, applicationId, label, `rootProject.name`, versions and prefs file as in Global Constraints.
  - Remove from `MainActivity`, `MapView`, `Telemetry`, `Navigator`, `TripScreen` and `Voice` everything plan 4 dropped from the web app: jobs, pickup, cargo, alerts, altitude/elevation, game GPS, drops, lane push, cruise, game switching (`Games`, `gk()`), distance scale, ferries, the Heavy mode, `fixText`, country names and map assets.
  - `MapData` keeps reading the ATS versions for now (Task 2 replaces it).
  - `UpdateCheck.REPO` becomes "johnevansau320/ACEVO-GPS"; keep `UpdateCheckTest`, updated.
  - Copy `.github/workflows/android.yml` from ATS with the artifact name `acevo-gps-debug-apk`.
- [ ] **Step 3: Write `FixtureTest.fixtureIsReadable`.** `Fixture.expect().getJSONObject("counts").getInt("nodes") == 17`, and `Fixture.mapFile().length() > 0`.
- [ ] **Step 4: Run** `gradle -p android testDebugUnitTest assembleDebug --console=plain`. Expected: `BUILD SUCCESSFUL`; `FixtureTest` and `UpdateCheckTest` pass, and `android/app/build/outputs/apk/debug/app-debug.apk` exists.
- [ ] **Step 5: Write and run `sync-web.ps1`**, then `sync-web.ps1 -Check`. Expected: exit 0.
- [ ] **Step 6: Commit** "Import the ETS2-ATS GPS Android app (7b94a3b) as AC EVO GPS, truck parts removed".

### Task 2: Reading acevomap.bin v11

**Files:**
- Modify: `android/app/src/main/java/com/acevogps/MapData.kt`
- Create: `.../Utm32.kt`
- Test: `.../MapDataTest.kt`

**Interfaces:**
- Consumes: `Fixture`.
- Produces:
  - `MapData.load(file: File): MapData`. It inflates zlib, accepts only v11, and throws `MapVersionException(version: Int)` with the Global Constraints message.
  - Per-edge arrays and functions, matching `web/mapdata.js` names:
    - `eWayId: LongArray`, `eFlags`, `eGrade`, `eSpeed`, `eName: Array<String?>`, `eRef: Array<String?>`
    - `isTwoWay(e)`, `isHidden(e)`, `isSpeedTagged(e)`, `roadText(e) = eRef[e] ?: eName[e]`, `lanesAtEntry(e)`, `laneMaskOf(e)`
    - `deFrom/deTo/deCount/deX/deZ`, `queryEdges(x, z, r, f)`
  - Lists:
    - `towns`, `addresses`, `places`, `pois`, `roadLabels`
    - `raceways: List<FloatArray>` (closed x,z polylines)
    - `nordschleifeEntry: Place?`
    - `utmOffset` for the frame
  - `Utm32.toLatLon(m: MapData, x: Float, z: Float): Pair<Double, Double>` and `fromLatLon`, ported from `Utm32.ToLatLon`.
  - `normalizeName(s: String): String`, as in `web/mapdata.js` (NFD, drop `\p{Mn}`, ß→ss, lower case).

- [ ] **Step 1: Write the tests.**
  - `readsTheFixtureCounts`: every key of `expect.counts` equals the loaded count.
  - `edgesMatchTheCSharpReader`: for each `expect.edges` entry, wayId, from, to, flags, grade, speed, name, ref, roadText, speedTagged, and length (±0.5) are equal.
  - `nordschleifeEntryIsFound`: the name equals `expect.nordschleife`.
  - `latLonMatches`: each `expect.latLon` point within 1e-6°.
  - `otherVersionsAreRefused`: a zlib stream of "ETSM" + version 10 throws `MapVersionException` whose message contains "version 10" and "reads version 11".
- [ ] **Step 2: Run** `--tests com.acevogps.MapDataTest`. Expected: FAIL (compile errors or wrong counts).
- [ ] **Step 3: Implement the reader.** Follow `src/AcEvoGps.Map/File/MapFileReader.cs` field by field (the writer is `MapFileWriter.cs`). Use `java.util.zip.InflaterInputStream` and a little-endian `ByteBuffer`.
- [ ] **Step 4: Run.** Expected: PASS, and the whole suite passes.
- [ ] **Step 5: Commit** "Android: read acevomap.bin v11".

### Task 3: Car state and the telemetry client

**Files:**
- Modify: `.../Telemetry.kt`
- Test: `.../TelemetryTest.kt`

**Interfaces:**
- Produces:
  - `enum class CarStatus { DRIVING, NOT_RUNNING, IN_MENUS, NOT_FREE_ROAM, PAUSED, NO_CALIBRATION }`
  - `data class CarState(val connected: Boolean, val paused: Boolean, val status: CarStatus, val hasPosition: Boolean, val x: Float, val z: Float, val reportedHeading: Float, val speedKmh: Float, val speedLimitKmh: Int)`
  - `fun parseCarState(j: JSONObject?): CarState`. Missing or invalid values read as NOT_RUNNING and 0, as in `parseCarState` in `web/telemetry.js`.
  - `fun statusText(s: CarStatus, place: String): String` and `fun noPositionText(s: CarStatus?): String`
  - `fun cleanHost(v: String): String`, moved out of MainActivity
  - `class TelemetryClient(host: () -> String, onState: (CarState) -> Unit, onStatus: (String) -> Unit, fetch: (String) -> Pair<Int, String> = ::httpGet)`
    - It polls `http://<host>:31388/api/telemetry`.
    - A 503 gives `onState(NOT_RUNNING)`.
    - An exception gives `onStatus("Cannot reach the PC at <host>")` after 3 failures in a row and keeps polling.
    - An empty host gives `onStatus("Set the PC address in Settings")`.
    - `pollOnce()` is internal, for tests.
  - `MotionFilter.update(s: CarState, nowMs: Long)` and `val haveFix: Boolean`.

- [ ] **Step 1: Write the tests.**
  - `parsesTheFixtureStates`: `expect.telemetry.driving` → DRIVING, x 120.5, z −340.25, heading 0.75, speed 87.5, limit 70. `noCalibration` → NO_CALIBRATION with `hasPosition` false.
  - `garbageReadsAsNotRunning`: `parseCarState(null)` and `parseCarState(JSONObject("{\"game\":{\"status\":\"flying\"}}"))` both give NOT_RUNNING.
  - `statusTextsMatchTheWindowsApp`: each status gives the text in `web/telemetry.js`, and DRIVING gives the place.
  - `cleansTypedAddresses` (Review Focus 1): `"http://192.168.1.5:31388/"`, `" 192.168.1.5 "` and `"192.168.1.5:31388"` → `"192.168.1.5"`; `"gaming-pc"` → `"gaming-pc"`.
  - `unreachablePcGivesAStatusNotAnException` (Review Focus 1): a `fetch` that throws `IOException` three times gives one `onStatus("Cannot reach the PC at 10.0.2.2")`, no exception, and the fourth (good) poll calls `onState`.
  - `a503MeansNotRunning`.
  - `aPositionWhilePausedIsTheFirstFix` (the plan-4 fix): a PAUSED state with a position on a new filter makes `haveFix` true at that position.
- [ ] **Step 2: Run** `--tests com.acevogps.TelemetryTest`. Expected: FAIL.
- [ ] **Step 3: Implement.** Port the client, `MotionFilter` and the texts from `web/telemetry.js`. `httpGet` uses `HttpURLConnection` with 2 s connect/read timeouts.
- [ ] **Step 4: Run.** Expected: PASS, and the suite passes.
- [ ] **Step 5: Commit** "Android: AC EVO car state from the Windows app".

### Task 4: Fastest/Scenic, not-drivable roads and speed limits

**Files:**
- Modify: `.../Router.kt`
- Create: `.../NotDrivable.kt`
- Test: `.../RouterTest.kt`, `.../NotDrivableTest.kt`

**Interfaces:**
- Consumes: `MapData`, `Utm32`.
- Produces:
  - `enum class RouteMode(val weights: FloatArray) { FASTEST(...), SCENIC(...) }`
  - `Router(m: MapData)`:
    - `snap(x, z, bearing: Float?, maxDist: Float): Snap?`
    - `route(startDe: Int, remaining: Float, destNode: Int, mode: RouteMode): RouteResult?`, where `RouteResult` has `edges: IntArray, lengthM: Float, timeS: Float`
    - `nearestMainNode(x, z): Int`
    - `speedLimitAt(x, z, bearing): Int` (km/h, 0 = none)
    - `setBlockedWays(ids: Set<Long>)`
    - `maxSpeedMps`
  - `data class NotDrivableRoad(val wayId: Long, val lat: Double, val lon: Double, val note: String)`
  - `object NotDrivable { fun parse(text: String?): List<NotDrivableRoad>; fun toJson(list: List<NotDrivableRoad>): String; fun at(m: MapData, r: Router, x: Float, z: Float): NotDrivableRoad? }`. `parse` returns an empty list for null, garbage or a wrong shape, and `toJson` writes the shape of `data/not-drivable.json`.

- [ ] **Step 1: Write the tests.**
  - `routesMatchTheCSharpRouter`: for each `expect.routes` case, snap at `start`, route to `dest.node` with `mode` from the case. Assert `startDe`, `remaining` (±0.5), `edges`, `lengthM` (±0.5) and `timeS` (±0.5). The parallel-fastest and parallel-scenic cases must give different `edges`.
  - `speedLimitsMatch`: each `expect.speedLimits` point gives its `kmh`.
  - `blockedWayIsAvoided`: blocking the first way of the tjunction route gives `null` or a route without that way.
  - `NotDrivableTest.exportHasTheDataFileShape`: one road gives `[{"wayId":70,"lat":…,"lon":…,"note":"Not drivable in the game"}]`, and `parse(toJson(x)) == x`.
  - `NotDrivableTest.corruptStoredListReadsAsEmpty` (Review Focus 3): `parse("{")`, `parse("{\"a\":1}")`, `parse("[{\"wayId\":\"x\"}]")` and `parse(null)` each return an empty list.
- [ ] **Step 2: Run** `--tests com.acevogps.RouterTest --tests com.acevogps.NotDrivableTest`. Expected: FAIL.
- [ ] **Step 3: Implement.** Port from `src/AcEvoGps.App/Router.cs` and `web/router.js`, with the same constants.
- [ ] **Step 4: Run.** Expected: PASS, and the suite passes.
- [ ] **Step 5: Commit** "Android: Fastest/Scenic routing, not-drivable roads and speed limits".

### Task 5: Place search

**Files:**
- Create: `.../PlaceSearch.kt`
- Test: `.../PlaceSearchTest.kt`

**Interfaces:**
- Consumes: `MapData`, `normalizeName`.
- Produces:
  - `data class SearchHit(val kind: String, val title: String, val subtitle: String, val x: Float, val z: Float)`. `kind` is one of `address`, `street`, `town`, `place`, `poi`, `nordschleife`.
  - `class PlaceSearch(m: MapData) { fun find(query: String, limit: Int = 20): List<SearchHit> }`, a port of `PlaceSearch.cs` / `web/search.js`.

- [ ] **Step 1: Write `matchesTheCSharpSearch`.** For all 20 `expect.search` queries, the hit list equals the expected one: same order, `kind`, `title`, `subtitle`, and x/z within 0.5.
- [ ] **Step 2: Run** `--tests com.acevogps.PlaceSearchTest`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS, and the suite passes.
- [ ] **Step 5: Commit** "Android: place search".

### Task 6: Navigator

**Files:**
- Modify: `.../Navigator.kt`
- Test: `.../NavigatorTest.kt`

**Interfaces:**
- Consumes: `Router`, `RouteResult`.
- Produces:
  - `Navigator(m, r)`:
    - `setRoute(res: RouteResult, remaining: Float)`
    - `maneuvers: List<Maneuver>`, where `Maneuver` has `turn: Turn, exitNo: Int, onto: String?, towards: String?, atM: Float`
    - `update(x, z, speedMps): NavState`, where `NavState` has `speech: String?, offRoute: Boolean, nextText: String`
    - `instruction(mv): String`
  - `Turn` keeps its ATS values. The fixture's names (`TurnLeft`, …) map to them by the table in `web/test/navigator.test.mjs`.

- [ ] **Step 1: Write the tests.**
  - `maneuversMatchTheCSharpNavigator`: for each `expect.routes` case, `turn`, `exitNo`, `onto`, `towards` and `atM` (±1) are equal.
  - `speechMatches`: drive from `probe` along the route at `probe.speedMps`, as `web/test/navigator.test.mjs` does. The spoken lines equal `speech` in order.
  - `quietAtParkingSpeed`: the probe 200 m before the tjunction turn at 2 m/s on a 20 km/h edge speaks nothing. At 20 m/s it speaks.
  - `offRouteAfter45mFor2s`: 50 m off the route for 1900 ms is not off route; for 2100 ms it is.
  - `roundaboutCountsCounterClockwise`: the roundabout case gives `exitNo` as expected (from the fixture).
- [ ] **Step 2: Run** `--tests com.acevogps.NavigatorTest`. Expected: FAIL.
- [ ] **Step 3: Implement.** Port from `Navigator.cs` / `web/navigator.js`: onto, OSM junction maneuvers and roundabouts, `assignTowards` by segment projection, and the constants. Remove the left-hand-traffic country switch.
- [ ] **Step 4: Run.** Expected: PASS, and the suite passes.
- [ ] **Step 5: Commit** "Android: road names, OSM junctions and roundabouts in guidance".

### Task 7: The Nordschleife detector and the guidance gate

**Files:**
- Create: `.../Guidance.kt`
- Test: `.../GuidanceTest.kt`

**Interfaces:**
- Produces:
  - `class RacewayDetector(m: MapData) { fun onRaceway(x: Float, z: Float): Boolean }`
  - `enum class GateState { GUIDE, ON_RACEWAY, HELD }`
  - `class GuidanceGate { fun update(status: CarStatus, onRaceway: Boolean, nowMs: Long): GateState }`, a port of `GuidanceGate.cs` with a 3000 ms grace.

- [ ] **Step 1: Write the tests.**
  - `racewayPointsMatch`: all 20 `expect.raceway` points give `onRaceway`.
  - `gateHoldsOnTheNordschleifeAndResumesAfterGrace`: ON_RACEWAY while on. Leaving gives HELD until 3000 ms, then GUIDE.
  - `gateHoldsWhenNotDriving`: PAUSED → HELD.
- [ ] **Step 2: Run** `--tests com.acevogps.GuidanceTest`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS, and the suite passes.
- [ ] **Step 5: Commit** "Android: Nordschleife detection and guidance gate".

### Task 8: Map view — raceway, shields, attribution, overview

**Files:**
- Create: `.../MapStyle.kt` (pure, testable on the JVM)
- Modify: `.../MapView.kt`
- Test: `.../MapStyleTest.kt`

**Interfaces:**
- Produces:
  - `object MapStyle`:
    - `const val ATTRIBUTION = "© OpenStreetMap contributors"`
    - `const val RACEWAY = 0xFFC81E24.toInt()`
    - `fun shield(ref: String): Pair<Int, Int>` (background, text): `A …` → `0xFF0040B0` / white; `B …` → `0xFFFFCC00` / black; others → white / black.
  - `MapView`:
    - `hasFix: Boolean` (no car marker without one)
    - `showOverview(cx: Float, cz: Float)`
    - `hidePlan()`: without a fix, keep the overview at the same centre (the plan-4 fix)
    - raceways drawn red under the roads with a white dash
    - the attribution drawn bottom right, above the bottom inset

- [ ] **Step 1: Write the tests.** `shieldColours` (A 61, B 258, L 92, K 12) and `attributionText`.
- [ ] **Step 2: Run** `--tests com.acevogps.MapStyleTest`. Expected: FAIL.
- [ ] **Step 3: Implement `MapStyle`.** Use it in `MapView` and port the drawing from `web/mapview.js` (raceway, shields, attribution, overview, no car without a fix, north-up overview at the Nordschleife on first load).
- [ ] **Step 4: Run.** Expected: PASS, and the suite passes. Then run `assembleDebug`.
- [ ] **Step 5: Commit** "Android: raceway, German shields, attribution and overview on the map".

### Task 9: The app — menus, search, map download and map watch

**Files:**
- Create: `.../MapFileStore.kt`, `.../MapWatch.kt`
- Modify: `.../MainActivity.kt`
- Test: `.../MapFileStoreTest.kt`, `.../MapWatchTest.kt`

**Interfaces:**
- Consumes: everything above.
- Produces:
  - `class MapFileStore(dir: File, fetch: (String) -> Pair<Int, ByteArray?>)` with `fun download(host: String): String?`. It returns null on success, or the message to show.
    - It writes `acevomap.bin.part`, checks it with `MapData.load`, then renames it over `acevomap.bin`.
    - On any failure it deletes the `.part` and leaves `acevomap.bin` alone.
    - Messages: the 404 message; "The map download was cut off. Try again."; the `MapVersionException` message.
  - `class MapWatch { fun onVersion(served: String?, loaded: String?, routeActive: Boolean, loading: Boolean): MapWatchAction; fun onLoaded(): MapWatchAction }`. `MapWatchAction` is one of `NONE`, `DOWNLOAD`, `REROUTE_AFTER_LOAD`, `REROUTE_NOW`. It is pure; MainActivity polls `/info` every 60 s, and calls `onLoaded` when a load finishes.
  - First-load retry: while no map is loaded and the host is set, retry every 10 s.
  - MainActivity wiring:
    - the menu and long-press items of Global Constraints
    - Search with `PlaceSearch` results (title and subtitle)
    - Nordschleife → route to `nordschleifeEntry` (or "The Nordschleife entry is not in this map")
    - the route-mode button cycling Fastest/Scenic
    - status from `statusText`, or "On the Nordschleife" from the gate
    - navTick only in `GUIDE`
    - the speed-limit sign from `speedLimitAt` while driving
    - not-drivable: mark, list count, export through `Intent.ACTION_SEND` (text/json, `not-drivable.json`), clear, and stored in prefs as `NotDrivable.toJson`
    - About/attribution in Settings

- [ ] **Step 1: Write the tests.**
  - `MapFileStoreTest.truncatedDownloadKeepsTheOldMap` (Review Focus 2): with the fixture map installed, a fetch returning the first 100 bytes gives the cut-off message. `acevomap.bin` is byte-equal to before, and there is no `.part` file.
  - `MapFileStoreTest.notFoundGivesTheNoMapMessage` (Review Focus 2): a 404 gives "No map is installed in AC EVO GPS on the PC yet", and the old file is kept.
  - `MapFileStoreTest.goodDownloadReplacesTheMap`.
  - `MapWatchTest.sameVersionDoesNothing`.
  - `MapWatchTest.newVersionDuringARouteReroutesAfterLoading` (Review Focus 5): `onVersion("2026.12.20-1", "2026.12.15-1", routeActive = true, loading = false) == DOWNLOAD`, then `onLoaded() == REROUTE_AFTER_LOAD`.
  - `MapWatchTest.routeStartedWhileLoadingIsKept`: while `loading` is true, `onVersion(...) == NONE`, and a later `onLoaded()` after a route was started gives `REROUTE_AFTER_LOAD` (the `pendingReroute` of plan 4).
- [ ] **Step 2: Run** `--tests com.acevogps.MapFileStoreTest --tests com.acevogps.MapWatchTest`. Expected: FAIL.
- [ ] **Step 3: Implement** the two classes and the MainActivity wiring.
- [ ] **Step 4: Run** the suite and `assembleDebug`. Expected: PASS and `BUILD SUCCESSFUL`.
- [ ] **Step 5: Commit** "Android: AC EVO menus, search, map download and map updates".

### Task 10: Trips and the planner in the AC EVO trip format

**Files:**
- Modify: `.../TripFile.kt`, `.../Planner.kt`, `.../TripScreen.kt`, `MainActivity.kt` (import/export picker types)
- Test: `.../TripFileTest.kt` (rewritten), `.../PlannerTest.kt`

**Interfaces:**
- Produces:
  - `TripFile.parse(text: String): TripParse`, where `TripParse` has `trips, skipped: Int, error: String?`
  - `TripFile.write(trips: List<TripData>, note: String): String`
  - `TripFile.parseStored(text: String?): List<TripData>`, for prefs: empty on garbage
  - `TripData` has `name, mode: String, start: Stop?, stops: List<Stop>, dest: Stop, lengthM: Float`
  - Export writes `<name>.acevotrip` via `ACTION_CREATE_DOCUMENT`. Import accepts `*/*` and checks the content.

- [ ] **Step 1: Write the tests.**
  - `readsTheFixtureTrip`: `Fixture.tripText()` parses to the trips in `sample.acevotrip` (names, modes, stops, x/z).
  - `roundTrips`: `parse(write(x)).trips == x`.
  - `rejectsAnAtsTripFile` (Review Focus 4): the ATS `windowsFile` text from the old test gives an error that says it is not an AC EVO GPS trip file, and no trips.
  - `unknownModeReadsAsFastest` (Review Focus 4): mode "HEAVY" → "FASTEST".
  - `oversizedFileIsRejected` (Review Focus 4): 1,000,001 characters gives an error. 201 trips keeps 200 and counts `skipped` 1. 51 stops keeps 50.
  - `longNamesAreClamped`: a 100-character name gives 80 characters.
  - `corruptStoredTripsReadAsEmpty` (Review Focus 3).
  - `PlannerTest.plansWithoutTheGame`: start, stop and destination on the fixture map give a route through all three.
- [ ] **Step 2: Run** `--tests com.acevogps.TripFileTest --tests com.acevogps.PlannerTest`. Expected: FAIL.
- [ ] **Step 3: Implement.** Port from `TripFile.cs` / `web/planner.js`, with the same texts.
- [ ] **Step 4: Run** the suite. Expected: PASS.
- [ ] **Step 5: Manual check on the emulator.**
  - Start the Windows app from ACEVO-GPS-Win with `dotnet run --project src/AcEvoGps.App -- --mapdata out/acevo-mapdata-2026.12.15-1.zip` (in the background; stop it by its task id afterwards).
  - Install the APK on AVD `clustertab`, set the PC address to `10.0.2.2`, and run "Save + download map". Then check:
    - The map draws at the Nordschleife with the circuit, a B 258 shield and the attribution; the status reads "AC EVO not running".
    - Search for "hauptstrasse adenau" finds Hauptstraße.
    - Plan a trip Nürburg → Hauptstraße, Adenau: about 11 km, and it does not run along the circuit.
    - A trip exported as `.acevotrip` imports in the web app and back.
  - Take a screenshot of each to the scratchpad. Record anything that differs from the web app as a finding and fix it test-first.
- [ ] **Step 6: Commit** "Android: trips and planner in the AC EVO trip format".

### Task 11: The Windows app gets the plan-4 fixes

**Files:**
- Modify: `src/AcEvoGps.App/MapControl.cs` (`HidePlan`), `src/AcEvoGps.App/Navigation.cs` (`OnCar`), `src/AcEvoGps.App/Telemetry.cs`
- Test: `tests/AcEvoGps.App.Tests/GuidanceTests.cs` (or a new `MapControlTests.cs`)

**Interfaces:**
- Produces:
  - `MotionFilter.TakesPosition(CarState s, bool haveFix): bool` (static). It is true for Driving, and for Paused with a position when there is no fix yet. `OnCar` uses it, so a start while paused shows the car.
  - `MapControl.HidePlan()` keeps `Free` and the overview centre when `HasFix` is false.

- [ ] **Step 1: Write the tests.**
  - `A_position_received_while_paused_is_the_first_fix`.
  - `Leaving_a_plan_preview_without_a_position_keeps_the_map`: on an STA thread, a `MapControl` with `HasFix = false`. `ShowOverview(100, 200)`, then show a plan, then `HidePlan()`. Assert `Free` and the centre (100, 200).
- [ ] **Step 2: Run** `dotnet test --filter "FullyQualifiedName~first_fix|FullyQualifiedName~plan_preview"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test`. Expected: all pass (App 100).
- [ ] **Step 5: Commit** "App: paused start and leaving a plan preview without a position (as the web app)".

### Task 12: The icon and the installer

**Files:**
- Create:
  - `tools/make-icon.ps1`
  - `src/AcEvoGps.App/Assets/app.ico`, `src/AcEvoGps.App/Assets/icon-512.png`
  - `build.ps1`, `build-installer.ps1`, `installer/AcEvoGps.iss`
- Replace: `web/favicon.png` (32), `web/apple-touch-icon.png` (180), `web/icon-192.png`, `web/icon-512.png`
- In ACEVO-GPS: `android/app/src/main/res/mipmap-*/ic_launcher.png` (48/72/96/144/192) and `ic_launcher_foreground.png` (108/162/216/324/432), `values/ic_launcher_background.xml`, `android/icon-512.png`
- Modify: `src/AcEvoGps.App/AcEvoGps.App.csproj` (`<ApplicationIcon>Assets\app.ico</ApplicationIcon>`, the ico as a WPF `Resource`), `MainWindow.xaml` (`Icon`), `.gitignore` (`publish/`, `installer/Output/`)
- Test: `tests/AcEvoGps.App.Tests/ReleaseFilesTests.cs`

**Interfaces:**
- Produces:
  - `tools/make-icon.ps1 [-AndroidRepo ..\ACEVO-GPS] [-Source picture]`.
    - Without `-Source` it draws the icon with System.Drawing: a dark rounded square (`#1E2329`), a red-and-white kerb ring (`#C81E24`/white) as a stylised circuit, and a white map pin in the middle. It contains no text and no logos.
    - With `-Source` it uses the given picture (cut out like ATS `make_icon.ps1`), so the owner can swap in their own artwork.
    - It writes every file listed above. The ico holds 16, 24, 32, 48, 64, 128 and 256.
  - `build.ps1`: `dotnet publish src/AcEvoGps.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish`.
  - `build-installer.ps1 [-SkipBuild] [-MapData out\acevo-mapdata-<v>.zip]`.
    - It reads `<Version>` from the csproj and calls ISCC with `/DAppVer=<v> /DMapData=<zip>`. The newest `out\acevo-mapdata-*.zip` is used when `-MapData` is not given.
    - It fails with "No map data package in out\" when there is none.
    - It prints `installer\Output\AcEvoGpsSetup-<v>.exe` and its size.
  - `installer/AcEvoGps.iss`:
    - `AppId={{3C9B7E21-8A4D-4F6B-9E2C-51D7A0B4C863}`, AppName "AC EVO GPS", `DefaultDirName={localappdata}\Programs\AC EVO GPS`
    - `PrivilegesRequired=lowest`, x64compatible, `CloseApplications=yes` with filter `AcEvoGps.exe`, `SetupIconFile=..\src\AcEvoGps.App\Assets\app.ico`
    - files: `publish\AcEvoGps.exe` → `{app}`, and `{#MapData}` → `{app}\mapdata\` (picked up by `MapStore.InstallBundledIfNewer`)
    - tasks: desktop icon, start when I log in (both unchecked)
    - Start-menu shortcut; postinstall "Start AC EVO GPS now"
    - On uninstall, ask "Also delete your saved settings, trips, not-drivable list and map data?" with `{userappdata}\ACEVO-GPS`, default No.

- [ ] **Step 1: Write the tests.**
  - `App_icon_has_every_size`: read the ICONDIR of `Assets/app.ico`. The sizes are {16, 24, 32, 48, 64, 128, 256}.
  - `Web_icons_have_their_sizes`: PNG IHDR of `web/icon-192.png` 192×192, `icon-512.png` 512, `apple-touch-icon.png` 180, `favicon.png` 32.
  - `Installer_is_per_user_and_bundles_the_map`: `installer/AcEvoGps.iss` contains `PrivilegesRequired=lowest`, `{localappdata}\Programs\AC EVO GPS`, `{app}\mapdata` and `ACEVO-GPS`, and has no `AppVersion=` line other than `{#AppVer}`.
- [ ] **Step 2: Run** `dotnet test --filter FullyQualifiedName~ReleaseFilesTests`. Expected: FAIL.
- [ ] **Step 3: Write `make-icon.ps1`** and run it with `-AndroidRepo ..\ACEVO-GPS`. Send `icon-512.png` to the owner with SendUserFile, so they can ask for changes or supply their own picture. Write the build scripts and the installer script, and add the icon to the csproj and window.
- [ ] **Step 4: Run** `dotnet test` (all pass) and `node --test "web/test/*.test.mjs"` (47 pass). Then run `powershell -File build-installer.ps1`. Expected: `installer\Output\AcEvoGpsSetup-0.3.0.exe` exists (the version becomes 1.0.0 in Task 13). The exe shows the new icon in Explorer, which the owner checks.
- [ ] **Step 5: Commit** in both repos: "New app icon" (ACEVO-GPS: launcher icon; run `sync-web.ps1` there for the web icons) and "Windows installer (per user) with the map bundled" (ACEVO-GPS-Win).

### Task 13: Release preparation (stops before publishing)

**Files:**
- Modify: `README.md` (ACEVO-GPS-Win), `src/AcEvoGps.App/AcEvoGps.App.csproj` (`<Version>1.0.0</Version>`)
- Create: `C:\Users\User\ACEVO-GPS\README.md`, `docs/release-checklist.md` (ACEVO-GPS-Win)

**Interfaces:**
- **READMEs** follow the ATS style, with the parts below.
  - **ACEVO-GPS-Win `README.md`:**
    - what it is, with the unofficial disclaimer
    - download and install (`AcEvoGpsSetup-1.0.0.exe`; Windows SmartScreen "More info → Run anyway")
    - the Windows Firewall prompt on first start: allow private networks, because port 31388 serves the phone and browser
    - the phone/tablet and browser apps, and the free-roam area and the Nordschleife (a destination only)
    - map updates, and not-drivable roads (how to send the export to the maintainer)
    - building from source, and the map data section kept
    - attribution and licence
  - **ACEVO-GPS `README.md`:**
    - what it is, with the disclaimer
    - the pipe diagram ` AC EVO ─► AC EVO GPS for Windows (:31388) ─► phone / tablet / browser`
    - install the APK from Releases, allowing "install unknown apps". The APK is signed with a debug key, so an update must come from the same release channel; uninstall first if Android refuses.
    - first run: PC address → Save + download map
    - features, the web copy, building (`gradle -p android assembleDebug`)
    - attribution and licence
- `docs/release-checklist.md` lists, in order:
  - **Gates** (owner):
    - plan 3 Task 11's in-game drive passed
    - a calibration in the package (`--calibration`)
    - `data/playable-area.json` no longer provisional, and a new map package built and its `mapdata-<v>` release ready
    - the Android app checked on a real phone during a drive
  - **Build:**
    - `build-installer.ps1`
    - `gradle -p android assembleDebug`, then copy the APK as `acevo-gps-1.0.0.apk`
    - `sync-web.ps1 -Check`
    - all tests
  - **Publish** (only on the owner's word). The exact commands, as text:
    - `gh repo create johnevansau320/ACEVO-GPS --public --source C:\Users\User\ACEVO-GPS`
    - pushes of the merged `main` branches
    - `gh release create mapdata-<v> out\acevo-mapdata-<v>.zip`
    - `gh release create v1.0.0 installer\Output\AcEvoGpsSetup-1.0.0.exe` (ACEVO-GPS-Win)
    - `gh release create v1.0.0 acevo-gps-1.0.0.apk` (ACEVO-GPS)
    - release notes from the README

- [ ] **Step 1: Write `Version_is_one_everywhere`** in `ReleaseFilesTests`. The csproj `<Version>` is "1.0.0", and `..\ACEVO-GPS\android\app\build.gradle.kts` (when that folder exists) has `versionName = "1.0.0"`.
- [ ] **Step 2: Run** it. Expected: FAIL (0.3.0).
- [ ] **Step 3: Set the versions.** Write both READMEs and the checklist. Run `sync-web.ps1` in ACEVO-GPS.
- [ ] **Step 4: Run** `dotnet test`, `node --test "web/test/*.test.mjs"`, `gradle -p android testDebugUnitTest assembleDebug`, `sync-web.ps1 -Check` and `build-installer.ps1`. Expected: everything passes, `AcEvoGpsSetup-1.0.0.exe` exists, and so does the APK.
- [ ] **Step 5: Commit** "Release 1.0.0: README, version and release checklist" (ACEVO-GPS-Win) and "README for 1.0.0" (ACEVO-GPS).
- [ ] **Step 6: Stop.** Tell the owner which gates are still open, and ask whether to publish. Publish nothing without that answer.
