# AC EVO GPS — Plan 2: Map data and map builder

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn OpenStreetMap data for the free-roam area into `acevomap.bin` — the ATS GPS map format extended with street names, addresses, places and the Nordschleife — and pack it with the calibration into a versioned map data package.

**Architecture:** A .NET 8 library `AcEvoGps.Map` reads an Overpass JSON extract, keeps drivable roads inside the playable-area polygon (minus the not-drivable list), builds the road graph, and writes `ETSM` version 11: the exact ETS2-ATS GPS version 10 layout (so the forked map view, router and navigator read it unchanged) followed by new AC EVO sections. A CLI `AcEvoMapTool` fetches the extract, builds, inspects, and packages. Map coordinates are a local metric frame on UTM 32N, not game coordinates; the Windows app (plan 3) converts telemetry with plan 1's `calibration.json`, so the map does not depend on the marker drive.

**Tech Stack:** C# / .NET 8, xUnit, `System.Text.Json`, `System.IO.Compression` (ZLibStream, ZipArchive), Overpass API (maintainer-run only).

**Spec:** `docs/superpowers/specs/2026-12-15-acevo-satnav-design.md` (Map building, Destination search, Constraints). Reference format: ETS2-ATS GPS `web/mapdata.js` and `MapBuilder/BuildMap.cs` (repos `johnevansau320/ETS2-ATS-GPS`, `-Win`), file version 10.

**Plan 2 of 5.** Branch `plan-2-map-data` from `plan-1-telemetry-and-recorder` (plan 1 is not merged yet). Plan 1's `Utm32` (namespace `AcEvoGps.Calibration`) is reused.

## Global Constraints

- New projects: `src/AcEvoGps.Map` (library, references `AcEvoGps.Telemetry` for `Utm32`/`Vec2`), `tests/AcEvoGps.Map.Tests`, `tools/AcEvoMapTool`. Target `net8.0-windows`, nullable on, root namespace `AcEvoGps.Map`. No new NuGet packages.
- **Map frame:** origin `(E0, N0)` = UTM 32N of the extract's bounding-box centre, rounded to the nearest 1000 m. Map `x = E − E0` (east), `z = −(N − N0)` (south), metres — the same orientation the ATS map uses (x east, z south).
- **File:** zlib-compressed (`ZLibStream`, `CompressionLevel.SmallestSize`), magic `ETSM`, `ushort` version **11**, `ushort` 0, then the ATS v10 sections in v10 order and encoding, then the AC EVO sections (Task 6). Strings are a `byte` length + UTF-8 bytes, so every string is cut to ≤255 bytes on a character boundary.
- **Edge encoding (v10):** `uint from, uint to, byte flags, byte cls, byte speed/5, byte width×4, uint jid, byte npts`, then `npts` × (`short dx, short dz`) in 0.25 m units, deltas from the previous point starting at the from-node; the first point is the from-node itself. Max 255 points per edge (split longer runs).
- **Flags:** bit0 two-way, bits1–2 grade (0 minor, 1 wide local, 2 expressway, 3 motorway), bit3 ferry (never set), bit4 hidden (never set), **bit5 speed limit is tagged in OSM** (new; the app shows a sign only then). **cls:** 0 local, 1 regional, 2 motorway, 3 junction-internal (never set).
- **Roads kept:** `highway` ∈ motorway, trunk, primary, secondary, tertiary (and their `_link`), unclassified, residential, living_street, service (except `service` = parking_aisle, driveway, drive-through); dropped when `access`/`motor_vehicle`/`motorcar` ∈ {no, private} unless a more specific of those three says yes/permissive/destination. `highway=raceway` is **never** in the graph: kept only as drawn lines.
- **Nordschleife destination:** OSM node 64685984 "Einfahrt Touristenfahrten Nordschleife" (50.3462586, 6.9661708) — written as place kind `Nordschleife`; if the extract lacks it, the builder fails with that message.
- **Bounding box** for the extract: south 50.30, west 6.85, north 50.42, east 7.05 (configurable).
- **Package** `acevo-mapdata-<yyyy.MM.dd>-<n>.zip`: `acevomap.bin`, `manifest.json`, `calibration.json` (when given), `playable-area.json`, `not-drivable.json`, `ATTRIBUTION.txt` ("Map data © OpenStreetMap contributors, available under the Open Database License (ODbL)"). **Ruling vs spec:** the spec says the app builds `acevomap.bin` locally from the package; here the package carries the built file instead — the build needs no game files, so every user would get the identical result, and the app stays simpler. A user's own not-drivable roads are applied by the app at runtime through the edge → OSM way id section (plan 3).
- **Deferred to later plans (say so in README):** lane arrows from `turn:lanes`, bridge heights (lift section written empty), landuse areas (areas section written empty).

## Review Focus

1. **A way that leaves and re-enters the playable area** (or the bbox): its inside runs become separate edges; no edge ever jumps straight across the outside. → Task 3 `Clip_splits_way_into_inside_runs`, Task 4 `Way_partly_outside_bbox_is_split_at_missing_nodes`.
2. **Closed ways and loops** (roundabouts whose first node is their last, a cul-de-sac loop): correct edges, no zero-length edge, no self-loop edge of one point. → Task 4 `Closed_roundabout_way_gives_ring_edges_and_one_jid`.
3. **Long or non-ASCII text** ("Hauptstraße", "Döttinger Höhe", a 300-byte name): stored as UTF-8, cut to ≤255 bytes without splitting a character. → Task 6 `Strings_are_cut_on_a_character_boundary`.
4. **Odd `maxspeed` values** ("signals", "walk", "50;30", "DE:urban", "30 mph", "none", garbage): never crash; tagged-flag only when a number was understood. → Task 2 `Maxspeed_parsing` theory.
5. **Roads cut off from the rest** (a lane inside the area whose only link runs outside): dropped so the router never offers an unreachable destination, and reported. → Task 4 `Only_largest_connected_component_is_kept`.

---

### Task 1: Map frame and Overpass reader

**Files:**
- Create: `src/AcEvoGps.Map/AcEvoGps.Map.csproj`, `src/AcEvoGps.Map/MapFrame.cs`, `src/AcEvoGps.Map/Osm/OsmData.cs`, `src/AcEvoGps.Map/Osm/OverpassReader.cs`, `tests/AcEvoGps.Map.Tests/AcEvoGps.Map.Tests.csproj`, `tests/AcEvoGps.Map.Tests/Fixtures/tiny.json` (hand-written Overpass JSON: 2 ways, 1 place node, 1 address node, one way referencing a node that is absent), `tests/AcEvoGps.Map.Tests/OsmTests.cs`
- Modify: `AcEvoGps.sln` (add the three projects as they appear)

**Interfaces:**
- Produces:
  - `public sealed record OsmNode(long Id, double Lat, double Lon, IReadOnlyDictionary<string,string> Tags)`
  - `public sealed record OsmWay(long Id, IReadOnlyList<long> NodeIds, IReadOnlyDictionary<string,string> Tags)`
  - `public sealed class OsmData { IReadOnlyDictionary<long, OsmNode> Nodes; IReadOnlyList<OsmWay> Ways; DateTimeOffset? Timestamp; }` (from `osm3s.timestamp_osm_base`)
  - `public static OsmData OverpassReader.Read(Stream json)`
  - `public sealed record MapFrame(double E0, double N0)` with `static MapFrame ForBounds(double south, double west, double north, double east)`, `Vec2 ToMap(double lat, double lon)` (x east, z south as `Vec2(X, Y=z)`), `(double Lat, double Lon) ToLatLon(Vec2 map)`, `Vec2 FromUtm(Vec2 en)`.

- [ ] **Step 1: Create projects** (library + xunit test, like plan 1's csproj files), `dotnet build` → `Build succeeded`.
- [ ] **Step 2: Failing tests:** `Reads_nodes_ways_tags_and_timestamp` (counts, a tag value with "ü", timestamp 2026-12-15T00:50:18Z); `Way_keeps_reference_to_missing_node` (the way's `NodeIds` still lists the absent id; `Nodes` lacks it); `Frame_origin_rounds_to_km` (bbox above → `E0`, `N0` multiples of 1000, within 1000 m of the centre's UTM); `Frame_axes_are_east_and_south` (a point 100 m north of the origin → z ≈ −100; 100 m east → x ≈ +100, ±0.5 m); `Frame_round_trips_lat_lon` (1e-7°).
- [ ] **Step 3: Run** `dotnet test` → FAIL (types missing). **Step 4: Implement** (`System.Text.Json` `JsonDocument`; elements of type node/way; tags optional). **Step 5: Run** → PASS. **Step 6: Commit** `"Map: OSM reader and map frame"`.

---

### Task 2: Road rules

**Files:**
- Create: `src/AcEvoGps.Map/Build/RoadRules.cs`
- Test: `tests/AcEvoGps.Map.Tests/RoadRulesTests.cs`

**Interfaces:**
- Produces:
  - `public enum Oneway { Both, Forward, Backward }`
  - `public sealed record RoadAttrs(int Grade, int Cls, int SpeedKmh, bool SpeedTagged, float WidthM, Oneway Oneway, bool IsRoundabout, string? Name, string? Ref)`
  - `public static RoadAttrs? RoadRules.Classify(IReadOnlyDictionary<string,string> tags)` — null when not a kept road (see Global Constraints), and for `highway=raceway`.
  - `public static bool RoadRules.IsRaceway(IReadOnlyDictionary<string,string> tags)`
  - `public static int? RoadRules.ParseMaxspeed(string? value)` — km/h or null.

Values to implement (default speed / grade / cls / width):

| highway | speed | grade | cls | width m |
|---|---|---|---|---|
| motorway | 130 | 3 | 2 | 11 |
| trunk | 100 | 2 | 1 | 9 |
| primary | 100 | 2 | 1 | 7.5 |
| secondary | 80 | 1 | 1 | 7 |
| tertiary | 70 | 1 | 0 | 6.5 |
| *_link | as parent −20 (min 40) | parent | parent | 5 |
| unclassified | 60 | 0 | 0 | 5.5 |
| residential | 50 | 0 | 0 | 5.5 |
| living_street | 10 | 0 | 0 | 4.5 |
| service | 20 | 0 | 0 | 4 |

`maxspeed` overrides the speed and sets `SpeedTagged`. Width: `width` tag (metres, number) else `lanes` × 3.25 else the table. Oneway: `oneway` yes/true/1 → Forward, -1/reverse → Backward, no → Both; `junction` roundabout/circular or `highway=motorway` imply Forward unless `oneway=no`. `IsRoundabout` for `junction` roundabout/circular. `Name` = `name`, `Ref` = `ref`.

- [ ] **Step 1: Failing tests:** `Classifies_highway_table` (theory over the table rows); `Drops_non_roads_and_private` (footway, cycleway, track, `access=private`, `service=driveway`, `highway=raceway` → null); `Access_private_but_motor_vehicle_destination_is_kept`; `Oneway_variants` (yes, -1, roundabout, roundabout with `oneway=no`, motorway); `Width_from_tag_then_lanes_then_table`; theory `Maxspeed_parsing`: "50"→50, "DE:urban"→50, "DE:rural"→100, "DE:motorway"→null, "none"→null, "30 mph"→48, "50;30"→30 (lowest), "signals"→null, "walk"→null, "abc"→null, ""→null, null→null.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS. **Step 5: Commit** `"Map: road rules"`.

---

### Task 3: Playable area and not-drivable list

**Files:**
- Create: `src/AcEvoGps.Map/Build/PlayableArea.cs`, `src/AcEvoGps.Map/Build/NotDrivable.cs`, `data/playable-area.json`, `data/not-drivable.json`
- Test: `tests/AcEvoGps.Map.Tests/AreaTests.cs`

**Interfaces:**
- Produces:
  - `playable-area.json`: `{ "provisional": bool, "note": string, "polygon": [ [lat, lon], ... ] }` (ring, not closed; ≥3 points).
  - `public sealed class PlayableArea { bool Provisional; static PlayableArea Load(string path); static PlayableArea FromPolygon(IReadOnlyList<(double Lat, double Lon)> ring, bool provisional = false); bool Contains(double lat, double lon); IReadOnlyList<IReadOnlyList<long>> Clip(IReadOnlyList<long> nodeIds, Func<long, (double Lat, double Lon)?> position); }` — `Clip` returns the maximal runs of consecutive nodes that exist and lie inside; runs of fewer than 2 nodes are dropped.
  - `not-drivable.json`: `[ { "wayId": long, "lat": double, "lon": double, "note": string } ]`.
  - `public sealed class NotDrivable { static NotDrivable Load(string path); bool IsBlocked(OsmWay way, Func<long,(double Lat,double Lon)?> position); }` — blocked when the id matches; otherwise, when the entry's point lies within 15 m of the way's line **and** the entry's id is absent from the extract (an OSM edit renumbered it).
- [ ] **Step 1: Failing tests:** `Contains_point_in_polygon` (square and a concave L-shape, point on the inside notch is outside); `Clip_splits_way_into_inside_runs` (nodes n1..n6 = in, out, in, in, out, in → exactly one run `[n3, n4]`; the single-node runs `[n1]` and `[n6]` are dropped); `Clip_treats_missing_nodes_as_gaps`; `NotDrivable_matches_by_id`; `NotDrivable_falls_back_to_position_when_id_is_gone`; `NotDrivable_ignores_position_when_id_still_exists`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement** (even–odd ray casting in lat/lon; point-to-segment distance in the map frame). Write `data/playable-area.json` as the bbox rectangle with `"provisional": true` and the note "Bounding box only. Replace with the outline of the free-roam area (from the game's map, or from calibrated drive recordings) before release." and `data/not-drivable.json` as `[]`. **Step 4: Run** → PASS. **Step 5: Commit** `"Map: playable area and not-drivable list"`.

---

### Task 4: Road graph builder

**Files:**
- Create: `src/AcEvoGps.Map/Build/RoadGraph.cs`, `src/AcEvoGps.Map/Build/GraphBuilder.cs`
- Test: `tests/AcEvoGps.Map.Tests/GraphBuilderTests.cs`, `tests/AcEvoGps.Map.Tests/OsmBuilder.cs` (test helper building `OsmData` in code: nodes on a metre grid around a fixed lat/lon, ways with tags)

**Interfaces:**
- Consumes: `OsmData`, `RoadRules`, `PlayableArea`, `NotDrivable`, `MapFrame`.
- Produces:
  - `public sealed record GraphEdge(int From, int To, int Flags, int Cls, int SpeedKmh, float WidthM, uint Jid, IReadOnlyList<Vec2> Points, long WayId, string? Name, string? Ref)` — `Points[0]` is node `From`, last is node `To`; `Flags` per Global Constraints.
  - `public sealed class RoadGraph { IReadOnlyList<Vec2> Nodes; IReadOnlyList<GraphEdge> Edges; IReadOnlyDictionary<uint, (int Arms, bool Roundabout)> Junctions; IReadOnlyList<IReadOnlyList<Vec2>> RacewayLines; BuildReport Report; }`
  - `public sealed record BuildReport(int WaysKept, int WaysBlocked, int WaysOutside, int EdgesDroppedDisconnected, int RacewayWays)`
  - `public static RoadGraph GraphBuilder.Build(OsmData osm, MapFrame frame, PlayableArea area, NotDrivable blocked)`
- Rules: graph nodes are OSM nodes used by ≥2 kept ways (or twice by one way), plus run ends; a way run is split at every graph node into edges. `Backward` ways are stored reversed as one-way; `Both` sets bit0. A run longer than 255 points splits at an extra graph node. A closed way splits at its graph nodes, and at its midpoint if it has none, so no edge starts and ends at the same node. Roundabout ways connected to each other share one `jid` (1, 2, …), listed in `Junctions` with `Roundabout = true` and `Arms` = number of distinct non-roundabout edges touching the ring (capped at 255); all other edges have `jid` 0. Points are de-duplicated when consecutive and closer than 0.25 m. Finally keep only the largest connected component (edges treated as undirected), counting dropped edges in the report. Raceway ways (clipped the same way) go to `RacewayLines`.
- [ ] **Step 1: Failing tests:** `Crossing_ways_split_into_four_edges`; `T_junction_splits_into_three_edges`; `Backward_oneway_is_reversed_and_one_way`; `Two_way_sets_bit0_and_grade_bits` (secondary → flags `1 | (1<<1)`); `Tagged_maxspeed_sets_bit5`; `Closed_roundabout_way_gives_ring_edges_and_one_jid` (4 arms → ring edges all one-way with the same jid, `Junctions[jid] == (4, true)`, no edge with From == To); `Long_way_is_split_at_255_points`; `Way_partly_outside_bbox_is_split_at_missing_nodes`; `Blocked_way_is_removed`; `Only_largest_connected_component_is_kept` (isolated lane → reported in `EdgesDroppedDisconnected`); `Raceway_is_drawn_not_routed` (a raceway touching a road: not in `Edges`, in `RacewayLines`, and the road is not split at the shared node).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS. **Step 5: Commit** `"Map: road graph builder"`.

---

### Task 5: Search content — towns, addresses, places, road labels

**Files:**
- Create: `src/AcEvoGps.Map/Build/SearchContent.cs`
- Test: `tests/AcEvoGps.Map.Tests/SearchContentTests.cs`

**Interfaces:**
- Consumes: `OsmData`, `MapFrame`, `PlayableArea`, `RoadGraph`.
- Produces:
  - `public sealed record Town(string Id, string Name, string Kind, Vec2 Pos)` — `Id` = `"osm-n<nodeId>"`; from nodes with `place` ∈ town, village, hamlet, suburb, inside the area.
  - `public sealed record Address(string Street, string HouseNumber, string Town, string? Postcode, Vec2 Pos)` — from nodes and ways with `addr:housenumber` and `addr:street` (way position = centroid of its nodes); `Town` = `addr:city`, else `addr:place`, else the nearest `Town` by distance; inside the area only.
  - `public enum PlaceKind : byte { Nordschleife = 1, Fuel = 2, Parking = 3, Named = 4 }`
  - `public sealed record Place(string Name, PlaceKind Kind, Vec2 Pos)` — the Nordschleife node (Global Constraints; error `"Nordschleife entry node 64685984 is not in the extract"` when absent), `amenity=fuel` (name or brand, else "Fuel station"), `amenity=parking` with a name, and named `tourism`/`amenity` points (viewpoint, restaurant, cafe, hotel, attraction).
  - `public sealed record RoadLabel(string Text, Vec2 Pos)` — one per distinct `ref`, at the middle point of its longest edge, plus one more for each further 2 km of that ref's total length (at the middles of its next-longest edges at least 2 km from earlier labels).
  - `public sealed record SearchData(IReadOnlyList<Town> Towns, IReadOnlyList<Address> Addresses, IReadOnlyList<Place> Places, IReadOnlyList<RoadLabel> RoadLabels)`; `public static SearchData SearchContent.Build(OsmData osm, MapFrame frame, PlayableArea area, RoadGraph graph)`
- [ ] **Step 1: Failing tests:** `Towns_from_place_nodes`; `Address_from_node_and_building_way`; `Address_town_falls_back_to_nearest_town`; `Address_outside_area_is_skipped`; `Nordschleife_place_is_required` (missing → `InvalidDataException` with the message above); `Fuel_without_name_gets_generic_name`; `Road_labels_one_per_ref_plus_every_2km`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS. **Step 5: Commit** `"Map: towns, addresses, places, road labels"`.

---

### Task 6: Map file writer and reader (ETSM v11)

**Files:**
- Create: `src/AcEvoGps.Map/File/MapFileWriter.cs`, `src/AcEvoGps.Map/File/MapFileReader.cs`, `src/AcEvoGps.Map/File/MapContents.cs`
- Test: `tests/AcEvoGps.Map.Tests/MapFileTests.cs`

**Interfaces:**
- Consumes: `RoadGraph`, `SearchData`, `MapFrame`.
- Produces:
  - `public static void MapFileWriter.Write(Stream output, MapFrame frame, RoadGraph graph, SearchData search)` (zlib)
  - `public sealed class MapContents` — `Version`, `Frame`, `Nodes`, `Edges` (as `GraphEdge`, points decoded at 0.25 m), `Junctions`, `Towns`, `RoadLabels`, `Addresses`, `Places`, `RacewayLines`; `public static MapContents MapFileReader.Read(Stream input)`.
- Layout after the 8-byte header: bounds `float minX, minZ, maxX, maxZ` (over all nodes and points, map frame) · nodes · junctions (`uint jid, byte arms, byte roundabout`) · edges (v10 encoding) · cities = `Towns` (`str id, str name, float x, float z`) · companies `uint 0` · POIs (`byte type, float x, float z`: Fuel places → 1, Parking places → 3) · lanes `uint 0` · company names `uint 0` · road labels (`str text, float x, float z`) · areas `uint 0` · borders `uint 0` · city countries: one row per town (`str id, str "DE"`) · lift `uint 0`. **AC EVO sections (v11), in this order:** geo (`double E0, double N0, str "EPSG:32632"`) · string table (`uint count`, then `str` each; index 0 is "") · edge text (per edge, in edge order: `uint nameIdx, uint refIdx`) · edge way ids (per edge `long`) · addresses (`uint count`; `uint streetIdx, str houseNumber, uint townIdx, uint postcodeIdx, float x, float z`) · places (`uint count`; `byte kind, str name, float x, float z`) · raceways (`uint count`; `ushort npts`, then `float x, float z` each).
- [ ] **Step 1: Failing tests:** `Round_trips_a_small_map` (graph + search from Task 4/5 fixtures → write → read: same node count, edge endpoints, flags, speeds, jids, names/refs, way ids, addresses, places, raceways; points within 0.125 m); `Header_and_first_edge_match_the_v10_layout` (decompress, then read magic/version/bounds/first node/first edge with raw `BinaryReader` at the documented offsets — an independent check that the forked ATS readers will parse it); `Strings_are_cut_on_a_character_boundary` (300 × "ß" name → stored bytes ≤255, decodes as 127 × "ß"); `Speed_is_written_in_5_kmh_steps` (48 → 45).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS. **Step 5: Commit** `"Map: ETSM v11 writer and reader"`.

---

### Task 7: AcEvoMapTool — fetch, build, info, package; first real map

**Files:**
- Create: `tools/AcEvoMapTool/AcEvoMapTool.csproj`, `tools/AcEvoMapTool/Program.cs`, `src/AcEvoGps.Map/Package/MapPackage.cs`, `data/README.md` (what each data file is, how to rebuild, ODbL note)
- Test: `tests/AcEvoGps.Map.Tests/PackageTests.cs`
- Modify: `README.md` (map tool usage, attribution, the deferred items from Global Constraints), `.gitignore` (`data/osm/`, `out/`)

**Interfaces:**
- Consumes: everything above; `CalibrationFile.Load` from plan 1 (to validate a given `calibration.json`).
- Produces:
  - `manifest.json`: `{ "packageVersion": "2026.12.15-1", "mapFileVersion": 11, "osmTimestamp", "created", "bbox": [s,w,n,e], "origin": [E0, N0], "playableAreaProvisional": bool, "hasCalibration": bool, "attribution": "Map data © OpenStreetMap contributors, ODbL" }`
  - `public static string MapPackage.Create(string outDir, string mapBinPath, string playableAreaPath, string notDrivablePath, string? calibrationPath, string packageVersion, DateTimeOffset? osmTimestamp, double[] bbox, MapFrame frame)` → zip path.
  - CLI: `AcEvoMapTool fetch [--bbox s,w,n,e] --out data/osm/eifel.json` (POSTs one Overpass QL query to `https://overpass-api.de/api/interpreter` with `User-Agent: acevo-gps-maptool/<version>`, timeout 180 s, gets all ways with `highway`, all nodes/ways with `addr:housenumber`, `place` nodes, `amenity`/`tourism` named nodes, node 64685984, with `out body; >; out skel qt;`) · `build --osm <json> --area data/playable-area.json --not-drivable data/not-drivable.json --out out/acevomap.bin` (prints the `BuildReport`, counts, a warning when the area is provisional) · `info <acevomap.bin>` (counts, bounds, origin, 5 sample towns/addresses, the Nordschleife place) · `package --map out/acevomap.bin [--calibration file] --version 2026.12.15-1 --out out/`.
- [ ] **Step 1: Failing test:** `Package_contains_all_files_and_manifest` (temp files in, zip out: the 6 entries, manifest values, `hasCalibration` false without one); `Package_rejects_an_invalid_calibration` (garbage file → `InvalidDataException`).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement** `MapPackage` and the CLI. **Step 4: Run** → PASS.
- [ ] **Step 5: Real run.** `fetch` (once; the extract is not committed), `build`, `info`. Expected: thousands of edges, `EdgesDroppedDisconnected` small relative to the total, towns include Adenau, Nürburg, Quiddelbach and Döttinger Höhe; an address on "Hauptstraße" in Adenau; the Nordschleife place at about map position of (50.3462586, 6.9661708); raceway lines present; file size under 2 MB. Record the numbers in `docs/findings/map-build.md`.
- [ ] **Step 6:** `package` without calibration (the marker drive has not happened) → zip with `hasCalibration: false`. Commit code, data files and findings (not the extract or the zip): `"Map: map tool and first Eifel build"`.
