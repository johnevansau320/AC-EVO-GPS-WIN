# AC EVO GPS — Plan 4: Web app

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The browser version of AC EVO GPS, for an iPad or any browser on the LAN. The Windows app serves it on port 31388, and it shows the car on the free-roam map, finds addresses, towns and the Nordschleife, and routes there with spoken guidance.

**Architecture:**
- Start from the ETS2-ATS GPS web app (plain browser scripts sharing globals, no build step), imported at a pinned commit into `web/`, and strip the truck and game-file parts.
- Then port to JavaScript what plan 3 added to the Windows app in C#:
  - reading `acevomap.bin` v11
  - the AC EVO telemetry shape and status
  - Fastest/Scenic routing with not-drivable roads and speed limits
  - place search
  - road names in prompts, maneuvers at OSM junctions and roundabouts, and quiet at parking speed
  - the Nordschleife detector and guidance gate
  - raceway drawing and the OSM attribution
  - the `acevogps-trip` file format
- The C# classes are the reference. A C# test writes a small fixture map and the results the C# code gives on it (search hits, routes, maneuvers, raceway checks, a trip file). The JS tests must reproduce those results exactly, so the two apps cannot drift apart unseen.

**Tech Stack:** Plain JavaScript (ES2022, classic `<script>` files, no modules, no bundler, no npm packages). Canvas 2D. Web Speech API. `DecompressionStream`. Tests use the Node 22+ built-in runner (`node --test`) and load the scripts into a `vm` context. The C# fixture writer uses xUnit in `tests/AcEvoGps.App.Tests`.

**Spec:** `docs/superpowers/specs/2026-12-15-acevo-satnav-design.md`. **Source:** `johnevansau320/ETS2-ATS-GPS-Win` at commit `dff9e7cc66d9554291edc535861613564629f57a` (1.13.0), folder `web/`, GPL-3.0, the owner's own code. The same commit was plan 3's source.

**Plan 4 of 5.** Branch `plan-4-web-app` from `plan-3-windows-app` (plans 1–3 are not merged yet). Plan 5 covers Android (which carries a copy of `web/`), the installer, the icon and the release. Plan 3's Task 11 (the in-game drive) is still open; nothing here depends on it.

## Global Constraints

- **Location and serving.**
  - The web app lives in `web/` at the repo root, flat (no subfolders except `web/test/`).
  - `src/AcEvoGps.App/AcEvoGps.App.csproj` already embeds `web/*.js`, `*.html`, `*.png` and `*.webmanifest`. `BuiltInServer` serves them at `/<name>` and `index.html` at `/`. `web/test/` is never embedded.
  - The page only talks to the PC that served it (same origin): `/map.bin`, `/info`, `/api/telemetry`, `/say`, `/update`.
  - No CDNs, web fonts, analytics or other hosts.
- **Browsers:** current Chrome, Edge and Firefox, and Safari / iPadOS **16.4 or later** (needed for `DecompressionStream`). Without `DecompressionStream`, show the message "This browser cannot read the map. It needs Safari / iPadOS 16.4 or later, or a current Chrome, Edge or Firefox." instead of a blank map.
- **Names and storage.**
  - Title and app name "AC EVO GPS", in `<title>`, `apple-mobile-web-app-title` and `manifest.webmanifest` `name`/`short_name`.
  - `localStorage` keys are prefixed `acevogps.` (no per-game keys).
  - The ATS icons stay until plan 5 brings the new icon.
- **Keep from ATS** (trimmed): `index.html`, `app.js`, `mapdata.js`, `router.js`, `navigator.js`, `telemetry.js` (MotionFilter and client), `mapview.js`, `planner.js`, `gfx.js`, `poiicons.js`, `units.js`, `menuhide.js`, the icons and the manifest.
- **Drop from ATS:**
  - `assets.js` and `countries.js`.
  - Jobs, pickup, the job banner, the trip page's job and truck cards, and cargo.
  - Fuel/rest/hill alerts, the altitude box, the elevation log and chart.
  - The game's GPS (`/gamegps`), drops (`/drops.json`), lane push (`/lanes`), cruise (`/cruise`), game switching, distance scale / "Sim" times, ferries, and the Heavy route type.
  - `fixText`/CP1252 repair (the Windows app sends clean UTF-8).
- **Menu:** Trip, Search, Nordschleife, Stops, Trips, Plan, route mode (Fastest/Scenic), Voice, POI, Stop, ⚙. The same entries as the Windows app.
- **Coordinates:**
  - Plan 2's map frame: x east, z south, metres.
  - Bearing `atan2(dx, −dz)`, radians, 0 = north, clockwise.
  - The telemetry `truck.placement.heading` is **a fraction of a turn, 0 = north, counter-clockwise**. The ATS `MotionFilter.reportedBearing` already reads it.
- **Map file:**
  - `/map.bin` is `acevomap.bin`: **zlib-compressed**, then the "ETSM" layout version **11**.
  - The layout is defined by `src/AcEvoGps.Map/File/MapFileWriter.cs`, and `MapFileReader.cs` is the reference reader.
  - Only version 11 is accepted. Any other version gives the message "This map file is version N; this app reads version 11. Update the Windows app and reload."
- **Telemetry JSON** is defined by `src/AcEvoGps.App/TelemetryJson.cs`:
  - `game.connected` (true only with a position), `game.paused`, `game.gameName` ("ACEVO")
  - `game.status`: one of `driving`, `notRunning`, `inMenus`, `notFreeRoam`, `paused`, `noCalibration`
  - `truck.placement.{x,y,z,heading}`, `truck.speed` (km/h), `navigation.speedLimit` (km/h, 0 = none)
  - The status texts are those of `MainWindow.StatusText`, and the no-position toast texts those of `MainWindow.NoPositionText`, word for word.
- **Behaviour parity with the Windows app.** Each JS port reproduces its C# class, with the same constants:
  - **Route modes:** Fastest `[1,1,1,1]`; Scenic `[0.8,0.8,1.6,2.8]` ("Prefers small roads").
  - **Off route:** 45 m for 2000 ms.
  - **Raceway detector:** 12 m, road margin 2 m.
  - **Raceway grace:** 3000 ms.
  - **Quiet at parking speed:** below 2.5 m/s on an edge with speed ≤ 20.
  - **Search:** scoring, ranking, normalisation and house-number rules as in `PlaceSearch.cs`.
  - **Roundabouts:** counter-clockwise.
- **Trip files:**
  - Format `"acevogps-trip"`, version 1, extension `.acevotrip`, with the same JSON fields and limits as `src/AcEvoGps.App/TripFile.cs`: 200 trips, 50 stops, 1,000,000 characters, 80-character names.
  - Files written by either app open in the other.
- **Not drivable roads (user list):**
  - Kept in `localStorage` `acevogps.notDrivable` as `[{ wayId, lat, lon, note }]`. This is the camelCase shape of `NotDrivable.Entry`, so an export from the browser can be merged like the Windows one.
  - Export downloads `not-drivable.json`.
- **OSM attribution** "© OpenStreetMap contributors" is always visible on the map, bottom right, above the bottom bar.
- **The Nordschleife** (raceway lines) is drawn, but routes never run along it. It is a destination only.
- **Tests:**
  - `node --test web/test/` must pass, and so must `dotnet test`.
  - JS tests live in `web/test/*.test.mjs`. `web/test/load.mjs` loads named scripts into one `vm` context with `TextDecoder`, `DecompressionStream`, `Response`, `Blob`, `performance` and a stub `localStorage`, and returns the requested globals (top-level `class`/`const` are reached by evaluating an object literal of their names in the same context).

## Review Focus

1. **Old or odd browsers:**
   - An iPad on iPadOS 15 (no `DecompressionStream`), or private browsing where `localStorage` throws.
   - Expected: the stated message instead of a blank page. Settings and trips work for the session and are just not kept.
   - → Task 2 `Without_DecompressionStream_the_message_names_the_browser_versions`; Task 1 `Storage_failures_do_not_throw`.
2. **The PC side changes under a running page:**
   - The Windows app is closed or restarted, or installs a newer map package while the page is open.
   - Expected: the status says "Can't reach AC EVO GPS on the PC - retrying", and the route is kept.
   - When `/info` reports a different `mapVersion`, the page reloads the map and keeps the destination by its position.
   - → Task 3 `Unreachable_pc_keeps_the_route_and_says_so`; Task 10 `Map_version_change_reloads_the_map`.
3. **Game not in free roam, paused, or no calibration:**
   - Expected: the status text says which of these it is, and there is no car marker.
   - Search, planner and trips work. Actions that need a position toast the cause (`NoPositionText`), and nothing is spoken.
   - → Task 3 `Status_texts_match_the_windows_app`; Task 7 `Gate_holds_while_not_driving`.
4. **Hostile or foreign files and names:**
   - A trip file that is too big, has the wrong format or a newer version, or carries HTML in its names.
   - OSM names with `<`, `&` or quotes in search results and on the map.
   - Expected: a clear rejection message; names are shown as text, never as HTML.
   - → Task 9 `Trip_file_limits_and_rejections`; Task 5 `Search_list_escapes_names`.
5. **A Nordschleife lap with a route set,** including the stretches beside service roads:
   - Expected: "On the Nordschleife", no prompts and no "Recalculating"; guidance resumes 3 s after leaving.
   - → Task 7 `Raceway_detector_matches_the_windows_app` (fixture points beside an 8 m service road) and `Gate_holds_on_raceway_and_resumes`.

---

### Task 1: Import the ATS web app and strip it to a free-roam shell

**Files:**
- Create: `web/*` (copied from the source commit's `web/`, then trimmed), `web/test/load.mjs`, `web/test/shell.test.mjs`
- Delete after copying: `web/assets.js`, `web/countries.js`
- Modify: `README.md` (a "Web app" section: open `http://<PC address>:31388/` on the iPad; Add to Home Screen; needs iPadOS 16.4+)

**Interfaces:**
- Produces:
  - `load(files: string[], names: string[]) → object` in `web/test/load.mjs`. It loads the files in order into one context and returns `{ name: value }`.
  - `const ls` in `app.js` with `get(k, d)` and `set(k, v)` over the `acevogps.` prefix, never throwing.
  - A no-op `MapView` path for "no map yet" that draws the text from `mapView.emptyText`.

- [ ] **Step 1: Write the failing tests** in `web/test/shell.test.mjs`:
  - `All_scripts_load`: every `<script src>` in `index.html`, loaded in order through `load` with a stub `document` (elements by id from `index.html`), throws nothing.
  - `Index_references_only_existing_files`: every `src`/`href` in `index.html` and every `icons[].src` in the manifest exists in `web/`.
  - `No_truck_endpoints_or_texts`: no file in `web/*.js|html` contains `/gamegps`, `/drops.json`, `/lanes`, `/cruise`, `assets.js`, `countries.js`, `Job Info`, `HEAVY`, `ferr` or `Sim `.
  - `Titles_say_ac_evo_gps`: the `<title>`, `apple-mobile-web-app-title` and manifest `name`.
  - `Storage_failures_do_not_throw`: with a `localStorage` whose methods throw, `ls.set` and `ls.get('x', 5) === 5` work.
- [ ] **Step 2: Run** `node --test web/test/` → FAIL (no `web/`). **Step 3: Implement:**
  - Copy the folder.
  - Strip per Global Constraints.
  - Rename the menu and labels.
  - Replace the ETS2 `ls` keys.
  - Make `onTruck` a stub that only moves the map, until Task 3.
- [ ] **Step 4: Run** → PASS, and `dotnet build src/AcEvoGps.App` embeds the new files.
- [ ] **Step 5: Commit** "Web: ATS web app imported and stripped to a free-roam shell".

### Task 2: Web fixture from the C# code, and MapData reads acevomap.bin

**Files:**
- Create: `tests/AcEvoGps.App.Tests/WebFixtureTests.cs`, `web/test/fixture/sample.acevomap.bin`, `web/test/fixture/expect.json`, `web/test/fixture/sample.acevotrip`, `web/test/mapdata.test.mjs`
- Modify: `web/mapdata.js`

**Interfaces:**
- Produces (C#): `WebFixtureTests.Fixture_is_current`. It builds the fixture network below with `OsmBuilder` → `GraphBuilder` → `SearchContent` → `MapFileWriter`, computes `expect.json` with the app's own C# classes, and compares both with the committed files.
  - With environment variable `ACEVO_WRITE_WEB_FIXTURE=1` it writes them instead.
  - The failure message says to run `ACEVO_WRITE_WEB_FIXTURE=1 dotnet test --filter Fixture_is_current`.
  - The fixture network contains:
    - The `GuidanceTests.TJunction` layout: unnamed road onto the B 258, town Adenau.
    - The four-arm counter-clockwise roundabout with the L 92 exit.
    - A raceway with a service road 8 m beside it for 300 m, and a road crossing it.
    - Towns Adenau, Nürburg and Döttinger Höhe; the Nordschleife entry node `64685984`.
    - Addresses "Hauptstraße 3" and "Hauptstraße 5" in Adenau (postcode 53518).
    - Two "Aral" fuel stations, one parking place.
    - A primary road with `maxspeed=70` and a parallel residential road, so Fastest and Scenic differ.
    - One name containing `<b>&"`, for Review Focus 4.
  - `expect.json` holds:
    - `counts` (nodes, edges, towns, addresses, places, raceways)
    - `edges` (for 5 named way ids: from, to, flags, speed, name, ref, length to 0.01 m)
    - `search` (each query of `PlaceSearchTests` plus "b 258", "aral", "<b>" → the first 5 hits' kind as a lowercase name, title, subtitle, x, z)
    - `routes` (3 cases: start x/z/heading, destination, mode → edge list, length, time, and each maneuver's turn, exitNo, onto, towards and the first spoken prompt)
    - `raceway` (20 points → `OnRaceway`: 6 on the circuit beside the service road, 6 on the service road, the crossing, and points 6 m and 30 m off the circuit)
    - `speedLimits` (5 points → km/h)
    - `latLon` (5 map points → `MapFrame.ToLatLon`)
    - `telemetry` (`TelemetryJson.From` of a driving state with heading 0.75, and of a no-calibration state)
  - `sample.acevotrip` is written by `TripFile` with two trips, one with a start and stops.
- Produces (JS):
  - `static async MapData.load(arrayBuffer) → MapData`. It inflates with `DecompressionStream('deflate')`, then calls `parse`.
  - `MapData.parse(raw)` for version 11. It keeps the ATS fields, which the v11 writer fills, and adds:
    - `frame {e0, n0}`
    - `eName`, `eRef` (string or null)
    - `eWayId` (`Float64Array`; way ids fit in 53 bits)
    - `addresses [{street, number, town, postcode, x, z}]`
    - `places [{kind, name, x, z}]`, `nordschleife` (the place of kind 1 or null)
    - `racewayX`, `racewayZ` (arrays of `Float32Array`)
    - `isSpeedTagged(e)` (flag 32), `roadText(e)` (`ref ?? name`)
    - `eGrade` from flag bits 1–2
    - `pois` from places of kind Fuel (2 → POI 1) and Parking (3 → POI 3)
    - `cities` from towns
  - `countryAt`, `findCompany` and the company, border and lift fields go.

- [ ] **Step 1: Write the C# fixture test and generate the fixture** (`ACEVO_WRITE_WEB_FIXTURE=1`). Then run it without the variable → PASS, and commit nothing yet.
- [ ] **Step 2: Write the failing JS tests** in `web/test/mapdata.test.mjs`:
  - `Reads_the_fixture_like_the_csharp_reader`: counts, and each `expect.edges` entry (length within 0.01 m), `nordschleife.name`, `roadText`, `isSpeedTagged`.
  - `Rejects_other_versions`: the fixture re-packed with version 10 → the stated message.
  - `Truncated_file_fails_with_a_message`: the first half of the file → an Error, not a hang.
  - `Without_DecompressionStream_the_message_names_the_browser_versions`.
- [ ] **Step 3: Run** `node --test web/test/` → FAIL. **Step 4: Implement** `mapdata.js`, and change `loadMap()` in `app.js` to use `MapData.load`. **Step 5: Run** both suites → PASS.
- [ ] **Step 6: Commit** "Web: MapData reads acevomap.bin; fixture shared with the C# code".

### Task 3: Telemetry from the Windows app

**Files:**
- Modify: `web/telemetry.js`, `web/app.js`
- Test: `web/test/telemetry.test.mjs`

**Interfaces:**
- Consumes: the telemetry JSON (Global Constraints).
- Produces:
  - `parseCarState(json) → { connected, paused, status, hasPosition, x, y, z, reportedHeadingDeg, speedKmh, speedLimitKmh }`, where `hasPosition = connected`.
  - `statusText(status, place)` and `noPositionText(status)` (texts from C#).
  - `TelemetryClient(onState, onStatus)`:
    - It polls `/api/telemetry` every 150 ms.
    - A 503 counts as "AC EVO not running", not as an error.
    - When unreachable it reports "Can't reach AC EVO GPS on the PC - retrying" and backs off 700 ms, then 2000 ms after 5 failures.
  - `onCar(s)` in `app.js`:
    - The motion filter updates only while `status === 'driving'`.
    - There is no car marker without a position.
    - The overview is shown at the Nordschleife when the position is lost.
    - It drives the speed and limit boxes.

- [ ] **Step 1: Write the failing tests:**
  - `Parses_the_windows_app_json`: both `expect.telemetry` documents → the fields; heading 0.75; the no-calibration one has no position.
  - `Status_texts_match_the_windows_app`: all six statuses; `noPositionText` for `noCalibration`, `notRunning` and `inMenus`.
  - `Missing_fields_read_as_not_running`: `{}` → status `notRunning`, no position, no NaN.
  - `Unreachable_pc_keeps_the_route_and_says_so`: a `fetch` stub that rejects → `onStatus` gets the text. `onState` is not called, so the app's route state is untouched.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "Web: car state from the Windows app".

### Task 4: Fastest/Scenic, not drivable roads, speed limits

**Files:**
- Modify: `web/router.js`, `web/app.js`
- Test: `web/test/router.test.mjs`

**Interfaces:**
- Produces:
  - `ROUTE_MODES = [Fastest, Scenic]`, with `byKey` falling back to Fastest.
  - `router.setBlockedWays(Set<number>)`, combined with `setAvoid` (as `Router.cs` `UpdateBlocked`).
  - `router.speedLimitAt(x, z, headingRad)`: snaps within 20 m; 0 when untagged.
  - The A* estimate uses the map's fastest road speed.
  - Ferry code goes.
  - Long-press menu "Not drivable in the game": adds `{ wayId, lat, lon, note: '' }`, deduplicated by wayId, to `acevogps.notDrivable`, then reroutes.
  - Settings: "Not drivable roads: n" with Export and Clear.
  - Lat/lon come from `MapFrame.ToLatLon`, ported as `frameToLatLon(frame, x, z)`: the UTM 32N inverse, ported from `Utm32.cs`.

- [ ] **Step 1: Write the failing tests:**
  - `Routes_match_the_windows_app`: for each `expect.routes` case: the same edge list, length within 0.5 m, time within 0.5 s.
  - `Scenic_takes_the_residential_road`.
  - `Blocked_way_is_avoided_and_cleared`.
  - `Speed_limits_match_the_windows_app`.
  - `Lat_lon_matches_the_windows_app`: each `expect.latLon` point within 1e-7 degrees.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "Web: Fastest/Scenic, not drivable roads, speed limits".

### Task 5: Destination search

**Files:**
- Create: `web/search.js` (added to `index.html` after `mapdata.js`)
- Modify: `web/app.js` (`showSearch`), `web/planner.js` (`pickPlace`, "Search for a place…")
- Test: `web/test/search.test.mjs`

**Interfaces:**
- Produces:
  - `class PlaceSearch(map)` with `find(query, max = 30) → [{ kind, title, subtitle, x, z }]`. The kinds are `nordschleife`, `town`, `address`, `street` and `place`.
  - It is a port of `PlaceSearch.cs`, including `normalize` and `words`.
  - The search dialog lists `title — subtitle` as text nodes.
  - The **Nordschleife** button routes to `map.nordschleife`, or toasts "Map not loaded yet".

- [ ] **Step 1: Write the failing tests:**
  - `Search_matches_the_windows_app`: every `expect.search` query gives the same hits in the same order.
  - `Search_list_escapes_names`: the `<b>&"` place is listed with its text intact and no element created from it (stub `document` records `innerHTML` writes, and there must be none with that name).
  - `Empty_query_lists_the_nordschleife_first`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "Web: address, street, town and place search".

### Task 6: Guidance text: road names, OSM junctions, roundabouts, quiet at parking speed

**Files:**
- Modify: `web/navigator.js`, `web/app.js` (turn bar and info line show " onto X")
- Test: `web/test/navigator.test.mjs`

**Interfaces:**
- Produces: `Navigator` as `Navigator.cs` after plan 3:
  - `maneuver.onto`
  - maneuvers at plain nodes, and OSM roundabouts as one maneuver counting exits counter-clockwise
  - `clockwise()` and `countryAt` removed
  - `assignTowards` projecting towns onto every segment
  - `update(x, z, speedMps, nowMs = performance.now())`, with off route after 2000 ms more than 45 m away
  - speech null below 2.5 m/s on an edge with speed ≤ 20, with the stage still used up
  - `phrase` inserts " onto X" before " towards Y"

- [ ] **Step 1: Write the failing tests:**
  - `Maneuvers_match_the_windows_app`: for each `expect.routes` case: turn, exitNo, onto and towards of every maneuver, and the first prompt string after `update` at the case's start.
  - `Off_route_needs_two_seconds`.
  - `Quiet_at_parking_speed`.
  - `No_prompt_where_the_road_just_continues`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "Web: road names in prompts, OSM junctions and roundabouts".

### Task 7: Nordschleife detection and the guidance gate

**Files:**
- Create: `web/guidance.js` (after `navigator.js` in `index.html`)
- Modify: `web/app.js` (`onCar` asks the gate; status "On the Nordschleife")
- Test: `web/test/guidance.test.mjs`

**Interfaces:**
- Produces:
  - `class RacewayDetector(map, router)` with `onRaceway(x, z)`, ported from `RacewayDetector.cs`.
  - `class GuidanceGate` with `update(status, onRaceway, nowMs) → 'guide' | 'hold' | 'onRaceway'`.
  - In hold and onRaceway, `navTick` is not called, so there is nothing spoken and no off-route counting; the route stays.

- [ ] **Step 1: Write the failing tests:**
  - `Raceway_detector_matches_the_windows_app`: every `expect.raceway` point.
  - `Gate_holds_while_not_driving`: five statuses → hold; driving → guide.
  - `Gate_holds_on_raceway_and_resumes`: times 0 / 1000 / 2999 / 4100, as in C#.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "Web: Nordschleife detection and guidance gate".

### Task 8: Map view: raceways, attribution, German shields, map without a car

**Files:**
- Modify: `web/mapview.js`
- Test: `web/test/mapview.test.mjs` (a recording fake `CanvasRenderingContext2D`: a Proxy that logs method calls and property sets)

**Interfaces:**
- Produces:
  - Raceway lines are drawn under the roads in red with a white dash on top (as `MapControl`).
  - The attribution is drawn bottom right, above `mapView.bottomInset` px. `app.js` sets that from `#bottom`'s height.
  - Shields: "A …" white on blue, "B …" black on yellow (`rgb(255,204,0)`), others black on white.
  - `showOverview(cx, cz)`: north-up and pannable while there is no position, and it follows the car once it has one.
  - No car marker without a position.
  - `emptyText` while there is no map.
  - Border, flag, company and drop-flag drawing goes.

- [ ] **Step 1: Write the failing tests:**
  - `Attribution_is_drawn_every_frame`: a `fillText` call with "© OpenStreetMap contributors" in a frame with a map and no position, and in one with a position.
  - `Raceway_is_stroked_before_roads`.
  - `Shield_colours` for "A 61", "B 258" and "L 92".
  - `No_car_marker_without_a_position`: no call of the car-arrow path.
  - `Overview_follows_the_car_once_it_has_a_position`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "Web: raceways, attribution, German shields, map without a car".

### Task 9: Trips and the planner in the acevogps-trip format

**Files:**
- Modify: `web/planner.js`, `web/app.js`
- Test: `web/test/trips.test.mjs`

**Interfaces:**
- Produces:
  - `TRIP_FORMAT = 'acevogps-trip'`.
  - The export file name ends `.acevotrip`; the import `accept` is `.acevotrip,.json`.
  - `parseTripFile(text) → { trips, skipped, error }`, with the messages of `TripFile.cs`:
    - "That file is too big to be a trip file"
    - "This is not an AC EVO GPS trip file"
    - "This trip file is from a newer version of AC EVO GPS - update the app"
  - Saved trips live in `acevogps.trips`.
  - The planner's places come from `PlaceSearch`.
  - The plan bar shows the length and the real time only (no Sim time).

- [ ] **Step 1: Write the failing tests:**
  - `Reads_the_windows_app_trip_file`: `fixture/sample.acevotrip` → 2 trips with the same names, stops and coordinates.
  - `Written_file_round_trips`.
  - `Trip_file_limits_and_rejections`: 1,000,001 chars; `ets2gps-trip`; version 2; 201 trips (200 kept, 1 skipped); a 120-character name cut to 80; a name `<img onerror>` kept as text.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** "Web: trips and planner in the AC EVO trip format".

### Task 10: Served by the Windows app, end to end

**Files:**
- Modify: `web/app.js` (map version watch), `tests/AcEvoGps.App.Tests/ServerTests.cs`, `README.md`
- Test: `web/test/app.test.mjs`, `ServerTests.Serves_the_web_app`

**Interfaces:**
- Produces:
  - Every 60 s, `app.js` reads `/info`. When `mapVersion` differs from the loaded one, it reloads `/map.bin`. If a destination is set it reroutes to the same x/z, and it toasts "Map updated to <version>".
  - Voice: browser speech by default; "Speak on the PC" posts to `/say` (kept from ATS).
  - `/update` still shows the Windows-app update note.

- [ ] **Step 1: Write the failing tests:**
  - `Map_version_change_reloads_the_map` (app.test.mjs, with stubs for `fetch` and the clock).
  - `Serves_the_web_app` (C#): `GET /` → 200, `text/html`, contains "AC EVO GPS". Every script in it → 200 with `application/javascript`. `GET /test/load.mjs` → 404.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** both suites → PASS.
- [ ] **Step 5: Manual run.**
  - Start `AcEvoGps.exe --mapdata out\acevo-mapdata-2026.12.15-1.zip` and open `http://127.0.0.1:31388/` in a browser.
  - Expected without the game:
    - The map is drawn north-up at the Nordschleife, with the attribution visible.
    - Status "AC EVO not running".
    - Search "hauptstrasse adenau" lists the street.
    - Plan → start "Nürburg", destination "Hauptstraße, Adenau" → a route is drawn that does not run along the circuit.
    - Fastest/Scenic changes or keeps the route.
    - Export a trip, then import it in the Windows app.
  - Note what could not be checked without the game. The in-game check joins plan 3's Task 11 drive.
- [ ] **Step 6: Commit** "Web: served by the Windows app, map updates followed".
