# AC EVO GPS: satnav for Assetto Corsa EVO free roam: design

Date: 2026-12-15
Status: draft for approval

## Intent

A turn-by-turn satnav for the free-roam map of Assetto Corsa EVO (the laser-scanned Eifel region around the Nürburgring), built the same way as the owner's existing ETS2-ATS GPS:

- a **Windows app** on the gaming PC that reads the car's live position, owns the map, guides with voice, and serves everything to other devices on the LAN;
- an **Android app** for a phone or tablet beside the wheel;
- a **web app** (iPad / any browser) served by the Windows app.

The owner wants to type a **destination or street address** (for example "Hauptstraße 12, Adenau"), pick **towns**, or pick **the Nordschleife**, and be guided there while driving in free roam.

Why: free roam is real roads without in-game navigation that suits a sim-racing setup; the ATS GPS already proves the pattern (second screen + voice), and the owner wants the same experience here.

## Goals

1. Live car position and heading on a heading-up road map, in all three apps.
2. Destination entry by street address, street name, town, named place (OSM POIs), or long-press on the map; a one-tap **Nordschleife** destination.
3. Routing over the free-roam road network with turn-by-turn guidance: green turn bar, distance to turn, then-turn box, voice prompts (Windows speech on the PC, Android TTS, browser speech), recalculation when off route.
4. Real street and road names in prompts ("turn left onto B258 towards Adenau") — OSM has the names ETS2 never had.
5. Speed limit sign from OSM `maxspeed` where tagged.
6. Waypoints, saved trips, the trip planner (plan without the game running), route types (Fastest / Scenic), avoid-road — carried over from ATS.
7. km/h and km by default, mph / miles as a setting.
8. Works as the map grows: Kunos plans to grow free roam from about 70 km² towards 1,600 km². Updating the playable area must be a data change, not a code change.

## Non-goals (v1)

- Anything truck-specific: jobs, Freight Market, Job Info screen, fuel/rest alerts, weigh stations, cruise-control assist, ferries/car trains, border flags, company logos, distance scale (AC EVO is 1:1, so distances are real).
- Voice *commands* / push-to-talk, the lane overlay window, TS Dispatch hand-off, instrument cluster integration. (Could come back later; not needed to navigate.)
- Racing on circuits (non-free-roam sessions): the app may simply show "not in free roam".
- iOS native app (the web app covers iPad as in ATS).
- Multiplayer awareness (other players on the map).

## Anti-goals

- Routing onto roads that exist in reality but are **not drivable in the game** (outside the playable boundary or closed off). A route the player can't follow is worse than no route.
- Requiring a third-party program to be installed or running (ATS needed the TruckSim server; here there is no need).
- Shipping game files or anything extracted from `content.kspkg`.
- Prompts that are noisy at racing speed: no repeats, no prompts inside parking areas.

## Constraints and facts found

- **Telemetry**: AC EVO publishes three Windows named shared-memory pages of its own (physics / graphics / static, ACC-style but EVO layouts). The graphics page has `car_coordinates[60][3]` world XYZ and the player car index; physics has speed. Community docs only, not official — layout to be verified. **Not yet confirmed that positions are filled in free-roam sessions.** References: albertowd/live-telemetry-evo `docs/SHARED_MEMORY.md`, dSyncro/acevo-shared-memory (Rust), ooocheckitout/py-acevo.
- **Game content** is in a single packed `content.kspkg`; we do not extract the road network from it.
- **Free roam is a 1:1 scan of real roads**, so OpenStreetMap is the road, name, address and speed-limit source. OSM data is ODbL: the apps must show "© OpenStreetMap contributors".
- Game world coordinates are assumed to be metres (to verify); OSM gets projected to a local metric projection (UTM zone 32N), so the game→map transform should be close to rotation + translation.
- Existing ATS code: Windows app is .NET 8 WPF, one self-contained exe, built-in HTTP server on a LAN port serving map + web app + telemetry (repo `ETS2-ATS-GPS-Win`); Android is Kotlin (repo `ETS2-ATS-GPS`, `android/`); web is plain JS modules (`web/`: mapview, router, navigator, planner, telemetry, units). Trips are shared as a plain JSON file.

## Approaches considered

| | Map source | Trade-offs |
|---|---|---|
| **A. OpenStreetMap + calibration (chosen)** | OSM roads/addresses for the region, aligned to game coordinates by a fitted transform, clipped to a playable-area polygon | Gives street addresses, names, speed limits for free; grows with the game by editing a polygon. Risk: OSM ≠ game in places (missing/extra roads), needs a one-time calibration. |
| B. Extract roads from `content.kspkg` | Game's own road data | Exact match to the game, but the pack is likely encrypted/undocumented, breaks with each update, no addresses or names, and shipping extracted data is off-limits. |
| C. Record driven traces | Build the graph from the player's own driving | Always matches the game, but the map is empty until driven; no addresses. |

Chosen: **A**, with C's idea kept as a tool: driven traces are recorded (locally) and shown, to spot places where OSM and the game disagree.

## Design

### Overall shape (same as ATS)

```
AC EVO shared memory ──► Windows app (C#/.NET 8 WPF)
                          ├─ map builder: OSM extract ─► acevomap.bin (cached in %APPDATA%\ACEVO-GPS)
                          ├─ routing / guidance / voice on PC
                          └─ built-in HTTP server :31388 ──► Android app (Kotlin)
                                                         └─► web app (browser / iPad)
```

Two new GitHub repos, mirroring ATS: `ACEVO-GPS-Win` (Windows app, which also carries `web/`) and `ACEVO-GPS` (Android app + web copy + README). Each starts as a copy of the matching ATS repo with the truck/game-file parts removed, so the map view, router, navigator, planner, trips, settings and UI chrome are reused rather than rewritten.

### Telemetry (Windows app)

- New `AcEvoTelemetry` reader replacing the TruckSim client: opens the three EVO shared-memory pages, reads at ~20 Hz: player car world position, speed, session status, whether a free-roam session is active.
- Heading: from the physics heading/yaw if present, otherwise from successive positions when moving.
- Served to the Android and web apps in the same JSON shape the ATS apps already consume (position, heading, speed, speed limit, game state), with `game: "acevo"`.
- States shown in the UI: *AC EVO not running*, *not in free roam*, *driving*.

### Map building (Windows app)

1. **Map data package (public release)**: the region's roads, address points/buildings with `addr:*`, place names (towns, villages) and useful POIs (fuel, parking, viewpoints, the Nordschleife entry) are extracted from OSM by a **developer tool** (Overpass query for the bounding box, run by the maintainer), together with `playable-area.json`, `not-drivable.json` and `calibration.json`, into one versioned **map data package**. Each release ships it inside the installer; it is also published as a release asset on GitHub. End users never query Overpass. The Windows app checks GitHub about once a day (like its existing update check) for a newer map data package and offers to download it, so a Kunos expansion reaches users without a new app build. The app builds `acevomap.bin` locally from the package.
2. **Playable area**: a polygon (lat/lon) of the free-roam area in `playable-area.json`. Roads are clipped to it. Updating for new Kunos expansions = editing this file and publishing a new map data package.
2b. **Not drivable in the game**: `not-drivable.json` lists OSM ways (by id, plus a lat/lon point as a fallback if ids change) that are inside the area but blocked, gated or absent in the game; they are removed at map build. Users get "Avoid road here" plus a "Not drivable in the game" option that adds the road to a local copy of this list (and can export it, so the maintainer can merge it into the next package). Recorded driven traces help spot such roads.
2c. **The Nordschleife** (and other `highway=raceway` ways) is **never part of the routing graph**: it is a destination only. Routes end at the free-roam access point (Döttinger Höhe / Touristenfahrten entry). The circuit is still drawn on the map; while the car is on it the app shows position and "On the Nordschleife", with no route prompts, and resumes guidance (if a destination is set) after the car leaves it.
3. **Calibration**: `calibration.json` holds pairs of (game XYZ, lat/lon) for 3+ known spots; a least-squares similarity transform (rotation, translation, scale checked ≈1) maps between game and map coordinates. The app ships with a calibration; a developer tool in Settings ("Add calibration point here") records the car's current game position against a map point the user clicks, to create/refresh it.
4. **Output**: `acevomap.bin` in the same binary layout family as the ATS map (roads with geometry, grade, lanes, one-way, max speed, heights optional) plus new tables for street names and an address index. Android and web download it from the PC exactly as they download the ATS map.

### Destination search (all three apps)

- One search box: matches house-number addresses ("Hauptstraße 12, Adenau" / "Adenau Hauptstraße 12"), streets ("Hauptstraße, Adenau"), towns/villages, and named POIs. Accent- and ß/ss-insensitive.
- Results list shows name + town; picking one routes to the nearest road point to it.
- Fixed quick destinations: **Nordschleife** (the free-roam access point onto the circuit, Döttinger Höhe / Touristenfahrten entry, taken from OSM or the calibration data) and the towns list.
- Long-press (right-click on Windows) on the map: Navigate here / Add as waypoint / Avoid road here — as ATS.

### Routing and guidance

- Reuse the ATS A* router and navigator on the new graph. Route types: **Fastest** (travel time from maxspeed/road class) and **Scenic** (prefers minor roads); the truck-oriented "Heavy" type is dropped.
- Prompts use OSM street `name` / `ref` and the next town ("onto L10 towards Nürburg"); roundabout exits counted counter-clockwise (Germany, right-hand traffic).
- Lane arrows where OSM has `turn:lanes`; hidden otherwise.
- Speed limit sign from `maxspeed` (German style); none shown when untagged.
- Recalculation when off route; no prompts below a crawl speed inside parking areas.

### Look

Same map style and layout as ATS (heading-up, 3D tilt whenever the map follows the car — at any speed, the owner's choice on 2026-12-16 — green turn bar, left menu that auto-hides), retitled *AC EVO GPS* with a new icon, OSM attribution in a corner. Driven traces (if enabled) drawn as a faint line.

### Background (added 2026-12-16, plan 6)

The owner asked for OpenStreetMap as the map's background. It is **drawn by the apps from OSM data in the map package**, not loaded as tiles: it works offline, lines up exactly with the roads and the car, turns smoothly with the heading-up and tilted views, and needs no tile server (the OSM tile servers' usage policy rules out a public app relying on them; paid tile services need a key that cannot be kept secret in a public app).

1. **What is drawn:** land use and land cover as filled areas (farmland, grass and meadows, forest, residential, commercial, industrial, parking, water) and buildings, plus rivers and streams as lines. Multipolygons (forests with clearings, lakes with islands) keep their holes. As on the standard OSM map, land use (residential, commercial, industrial) is drawn first and the fields, parks and woods inside it on top, then parking, water and buildings (amended after plan 6's final review).
2. **Two map styles** in all three apps, Settings > Map style: **OpenStreetMap** (light, colours after the standard OSM map; the default) and **Dark** (the ATS road-atlas look, with muted areas). Switching applies at once. Roads, town names and other text on the map follow the style.
3. **Data:** the maintainer's map tool fetches the areas with the roads, clips them to the extract's box (the land beyond the playable area is shown as scenery; roads are still clipped to the playable area), simplifies them, and writes them into the map file, which becomes version 12. The package stays small enough to ship in the installer and to download to a phone (target under 6 MB).
4. **Speed:** small shapes (under about 2 px on screen) are skipped, so a zoomed-out view does not draw thousands of buildings; the map stays smooth while driving.

### Units

km/h, km by default; Settings > Units: Metric / Imperial.

### Spike first (throwaway), then a recorder

Before building anything else: a tiny console test that reads the EVO shared memory and prints the player's position and speed while driving in free roam. It proves (a) positions are filled in free roam, (b) the units are metres, (c) which axis is "up". If positions are not available in free roam, stop and come back to the owner: the whole design depends on it.

The owner does all in-game driving (the builder cannot). So the next piece is a small **telemetry recorder** (kept as a developer tool, later folded into the Windows app as "Record drive"): it logs timestamped game position/speed to a file while the owner drives, with a hotkey to drop a named marker ("Adenau church", "Döttinger Höhe gate"). Calibration is fitted offline from those markers against OSM, and the logs double as driven traces for checking the playable area and not-drivable roads.

### Release

Public, like the ATS apps: GitHub releases for both repos, an installer for Windows (Inno Setup, per-user, as ATS), a signed-by-debug-key APK as ATS does, the web app served by the Windows app, README in the ATS style, and a page on the owner's website. OSM attribution ("© OpenStreetMap contributors", ODbL) in all three apps and in the README.

## Decided by the owner

- Three apps: Windows, Android, web — like ATS.
- Destinations: street address, towns, the Nordschleife.
- The OSM-based approach and the reuse of the ATS apps ("sounds right, run with it").
- **Public release.**
- **Nordschleife is a destination only**, never a road routes run along.

## Calls made by the designer (owner can override)

- OSM data shipped as a versioned map data package built by the maintainer (no Overpass calls by users); the app checks GitHub for newer packages.
- A `not-drivable.json` override list plus a "Not drivable in the game" option on "Avoid road here".
- The owner drives; a telemetry recorder with named markers feeds calibration and the playable-area checks.
- New repos `ACEVO-GPS-Win` and `ACEVO-GPS`, copied from the ATS repos, not branches of them.
- HTTP port 31388 (so it can run alongside the ATS GPS on 31378).
- Voice commands, lane overlay, dispatcher hand-off dropped for v1.
- Route types Fastest / Scenic.

## Left to the builder

- Exact EVO shared-memory struct layouts and field offsets (verify against the spike).
- Map-file versioning details and how the address index is encoded.
- The fuzzy-matching method for search.
- Initial playable-area polygon and initial calibration points (needs a session in the game; the owner can help by driving to named spots).
- Icon artwork.
