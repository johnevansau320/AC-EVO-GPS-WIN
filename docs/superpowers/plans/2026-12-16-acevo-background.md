# AC EVO GPS — Plan 6: OpenStreetMap background

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Draw an OpenStreetMap-style background in all three apps. It covers land use, forests, water, buildings, rivers and streams, taken from OSM data in the map package. There is a choice of an OpenStreetMap (light) style and a Dark style.

**Architecture:**
- **Map tool and map library:**
  - The fetch also downloads area tags, including multipolygon relations.
  - A new `BackgroundBuilder` turns them into rings: classified, oriented, clipped, simplified.
  - The map file becomes version 12. It fills the areas section, which was already in the layout but empty. Inner rings are marked with a flag bit. A waterways section is added at the end.
- **Renderers:** all three apps already have an area pass inherited from ATS (`m.areas`, drawn under the roads). That pass is rewritten:
  - one fill per kind, in kind order, with the nonzero rule (holes are wound the opposite way to outer rings);
  - shapes under 2 px on screen are skipped;
  - rings are clipped at the near edge of the tilted view.
- **Styles:** a palette per style replaces the hard-coded colours.
  - The C# palette is the source. The C#-written web fixture (`web/test/fixture/expect.json`) carries it.
  - The JS and Kotlin tests check that their palettes match it, the same way the routing results are kept in step.

**Tech Stack:** as plans 3–5.
- .NET 8 / WPF / xUnit.
- The web app: plain ES files, tested with `node --test`.
- Android: Kotlin 1.9.24, AGP 8.5.2, JUnit 4, no third-party libraries.

**Spec:** `docs/superpowers/specs/2026-12-15-acevo-satnav-design.md`, section "Background (added 2026-12-16, plan 6)".

**Branches:**
- ACEVO-GPS-Win: `plan-6-background`, from `plan-5-release` (already created).
- ACEVO-GPS: `plan-6-background`, from `plan-5-android` (created in Task 7).

## Global Constraints

- **Git and publishing:**
  - Commit only on the plan branches.
  - Never push, merge, tag, release or publish without the owner's word.
  - Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **Network:** no new network use in the apps. Only the maintainer's `fetch` talks to `overpass-api.de`, with the existing generic User-Agent.
- **Map file version 12.** It replaces version 11 everywhere:
  - `MapFileWriter.FileVersion`
  - `MapStore.MapFileVersion`
  - the web and Android readers and their messages ("this app reads version 12")
  - the package manifest
- **Area kinds** (the byte value is also the draw order, lowest first). Precedence: building > water > parking > landuse > natural/leisure.

  | Value | Kind | OSM tags |
  |---|---|---|
  | 1 | Farmland | `landuse` = farmland, farmyard, orchard, vineyard, allotments, plant_nursery |
  | 2 | Grass | `landuse` = meadow, grass, village_green, recreation_ground, cemetery; `leisure` = park, pitch, golf_course, garden; `natural` = grassland, heath, scrub |
  | 3 | Forest | `landuse` = forest; `natural` = wood |
  | 4 | Residential | `landuse` = residential |
  | 5 | Commercial | `landuse` = commercial, retail |
  | 6 | Industrial | `landuse` = industrial, railway, quarry, construction, garages |
  | 7 | Parking | `amenity` = parking |
  | 8 | Water | `natural` = water; `landuse` = reservoir, basin; `waterway` = riverbank |
  | 9 | Building | `building` = any value except `no` |

- **Waterway kinds:**
  - 1 = River (`waterway=river` or `canal`), 6 m wide.
  - 2 = Stream (`waterway=stream`), 2 m wide, drawn only at ≥ 0.25 px per metre.
- **Geometry rules:**
  - Outer rings have a positive signed area, holes a negative one. The signed area of (x, z) is ½ Σ (x_i·z_{i+1} − x_{i+1}·z_i).
  - Simplification (Douglas–Peucker) uses 1.0 m, and 0.3 m for buildings.
  - A ring is dropped when:
    - it has fewer than 3 distinct points after clipping and simplifying, or
    - its area is under 100 m² (under 4 m² for buildings), or
    - it has more than 65 535 points.
  - The clip box is the axis-aligned map-coordinate box of the extract's four bbox corners, grown by 200 m.
- **File layout, version 12:**
  - **Areas section** (where v11 wrote `0u`): `u32 count`, then for each record `u8 kind | 0x80 if it is a hole`, `u16 n`, then `n × (f32 x, f32 z)`. Each hole record follows its outer ring. Readers skip:
    - a hole that comes before any outer ring;
    - kinds 0 or above 9.
  - **Waterways section** (new, after the raceways): `u32 count`, then for each line `u8 kind`, `u16 n`, then `n × (f32 x, f32 z)`.
- **Palettes.** `#rrggbb`, with the same keys in all three apps:

  | Key | OpenStreetMap (`osm`, default) | Dark (`dark`) |
  |---|---|---|
  | bg | #f2efe9 | #222836 |
  | farmland | #eef0d5 | #283040 |
  | grass | #cdebb0 | #2a3a3a |
  | forest | #add19e | #24382f |
  | residential | #e0dfdf | #30374a |
  | commercial | #f2dad9 | #3a3446 |
  | industrial | #ebdbe8 | #34344a |
  | parking | #eeeeee | #38404f |
  | water | #aad3df | #1d4560 |
  | building | #d9d0c9 | #424a5c |
  | waterway | #aad3df | #2a5a7a |
  | road0 / casing0 | #ffffff / #b0b0b0 | #466080 / #1a202c |
  | road1 / casing1 | #fcd6a4 / #c08a40 | #547296 / #1a202c |
  | road2 / casing2 | #e892a2 / #c0506a | #ecbe5a / #785418 |
  | road3 / casing3 | #ffffff / #b0b0b0 | #405876 / #1a202c |
  | text / halo | #282830 / #ffffff | #dce2ec / #0a0c14 |

  The route, car, pins, shields, raceway and POI colours do not change between styles.
- **The setting:**
  - Stored as `osm` or `dark`; any other value reads as `osm`.
  - The label is "Map style", with the choices "OpenStreetMap" and "Dark".
  - Windows: `Config.MapStyle`. Web: `localStorage` key `map_style`. Android: prefs key `map_style`.
  - A change applies at once, without a restart.
- **Text on the map** uses `text`, with a 1.5 px `halo` shadow. That covers town names, the empty-map and "Waiting for the game…" messages, and the attribution.
- **Test commands:**
  - In `C:\Users\User\ACEVO-GPS-Win`: `dotnet test` and `node --test "web/test/*.test.mjs"`.
  - In `C:\Users\User\ACEVO-GPS`: `gradle -p android testDebugUnitTest assembleDebug --console=plain` and `.\sync-web.ps1 -Check`.

## Review Focus

1. **A forest that reaches behind the camera in the tilted view** must still be filled up to the near edge. Today any area with one point behind the camera is skipped, so the whole forest would blink out. Covered by the near-edge tests in Tasks 4, 6 and 7.
2. **Areas cut by the edge of the extract:**
   - Way nodes outside the box are missing in a bbox-filtered download. Task 1 fetches with per-statement bboxes, so the recursion returns every node.
   - A ring that still has a missing node is dropped, never drawn with a jump.
   - Test: `Ring_with_a_missing_node_is_dropped`.
3. **Multipolygons the builder can't assemble cleanly:**
   - member ways out of order or reversed: joined;
   - a chain that never closes: dropped;
   - two outer rings with one hole: the hole goes to the outer ring that contains it;
   - a hole outside every outer ring: dropped.
   - Tests in Task 2.
4. **Switching the style while driving** changes everything at once, with nothing left in the old style: background, areas, roads, text and the horizon fade of the tilted view. Tests in Tasks 4 and 6.
5. **A town with thousands of buildings, zoomed out** must not stall the frame: tiny shapes are skipped (test in Tasks 4 and 6). Task 8 also measures a frame over Adenau in the browser.

---

### Task 1: Fetch areas and read relations

**Files:**
- Create: `src/AcEvoGps.Map/Osm/OverpassQuery.cs`
- Modify: `src/AcEvoGps.Map/Osm/OsmData.cs`, `src/AcEvoGps.Map/Osm/OverpassReader.cs`, `tools/AcEvoMapTool/Program.cs` (uses `OverpassQuery.Build`)
- Modify: `tests/AcEvoGps.Map.Tests/OsmTests.cs`, `tests/AcEvoGps.Map.Tests/OsmBuilder.cs`, and `tests/AcEvoGps.App.Tests/OsmBuilder.cs` (both get `.Relation`)

**Interfaces:**
- Produces:
  - `public sealed record OsmMember(string Type, long Ref, string Role);`
  - `public sealed record OsmRelation(long Id, IReadOnlyList<OsmMember> Members, IReadOnlyDictionary<string, string> Tags);`
  - `OsmData` gains `IReadOnlyList<OsmRelation> Relations`, through a new constructor parameter that defaults to empty, so existing callers still compile.
  - `OsmBuilder.Relation(long id, (string Type, long Ref, string Role)[] members, params string[] tags)`.
  - `AcEvoGps.Map.Osm.OverpassQuery.Build(double[] bbox): string` (south, west, north, east): the fetch query moves here from `Program.Fetch`, so the Map tests can check it.

- [ ] **Step 1: Write the failing tests** in `OsmTests.cs`:
  - `Relations_are_read_with_members_and_roles`: an Overpass JSON with one `relation` (tags `type=multipolygon`, `natural=wood`; members way 5 "outer", way 6 "inner", node 7 "") gives `Relations[0].Members` equal to those three in order, with `Tags["natural"] == "wood"`.
  - `Query_fetches_areas_with_whole_geometry`: the built query has no `[bbox:` header. It contains `way["landuse"](50.3,6.85,50.42,7.05)`, `relation["type"="multipolygon"]["landuse"](...)`, `way["building"](...)`, `way["waterway"](...)` and `way["highway"](...)`, and ends with `out body;\n>;\nout skel qt;`.
- [ ] **Step 2: Run** `dotnet test tests/AcEvoGps.Map.Tests --filter Osm`. Expected: both FAIL (no `Relations`, no query builder).
- [ ] **Step 3: Implement.**
  - The reader keeps relations; unknown member types are kept as given.
  - The query has one statement per line, each with `({bbox})`:
    - the existing ones;
    - plus `way` and `relation["type"="multipolygon"]` for each of `landuse`, `natural`, `leisure`, `building`, `waterway`, `amenity=parking`.
  - Drop the global `[bbox:…]`. A global bbox also filters the `>` recursion, and that leaves area rings with missing nodes at the box edge.
- [ ] **Step 4: Run** `dotnet test`. Expected: all pass.
- [ ] **Step 5: Commit** "Map tool: fetch land use, water and buildings with whole geometry".

### Task 2: BackgroundBuilder

**Files:**
- Create: `src/AcEvoGps.Map/Build/Background.cs` (types and builder)
- Test: `tests/AcEvoGps.Map.Tests/BackgroundTests.cs`

**Interfaces:**
- Consumes: `OsmData.Relations` (Task 1).
- Produces, in namespace `AcEvoGps.Map.Build`:
  - `public enum AreaKind : byte { Farmland = 1, Grass, Forest, Residential, Commercial, Industrial, Parking, Water, Building }`
  - `public enum WaterwayKind : byte { River = 1, Stream = 2 }`
  - `public sealed record AreaShape(AreaKind Kind, IReadOnlyList<Vec2> Outer, IReadOnlyList<IReadOnlyList<Vec2>> Holes);` Rings are open: the first point is not repeated.
  - `public sealed record Waterway(WaterwayKind Kind, IReadOnlyList<Vec2> Points);`
  - `public sealed record BackgroundData(IReadOnlyList<AreaShape> Areas, IReadOnlyList<Waterway> Waterways) { public static readonly BackgroundData Empty; }`
  - `public static class BackgroundBuilder`:
    - `static AreaKind? Classify(IReadOnlyDictionary<string, string> tags)`
    - `static WaterwayKind? ClassifyWaterway(IReadOnlyDictionary<string, string> tags)`
    - `static double SignedArea(IReadOnlyList<Vec2> ring)`
    - `static BackgroundData Build(OsmData osm, MapFrame frame, double[] bbox)`, where bbox is south, west, north, east.
  - Areas come out sorted by kind; inside a kind, in input order.

- [ ] **Step 1: Write the failing tests.** Use the Map tests' `OsmBuilder`, coordinates in metres east/north of the frame origin, and the bbox `{50.30, 6.85, 50.42, 7.05}`.
  - `Tags_are_classified_by_the_table`: one `[InlineData]` row per table line in Global Constraints. Also:
    - `building=no` → null;
    - `building=yes` + `landuse=residential` → Building;
    - `natural=water` + `landuse=meadow` → Water;
    - `highway=residential` alone → null.
  - `Closed_way_becomes_an_area_with_positive_winding`: a square way, 100 m a side, tagged `landuse=forest` and given clockwise as seen on the map → one Forest shape, with `SignedArea(Outer) > 0` and an area of 10 000 ± 1 m².
  - `Open_way_is_not_an_area`: the same nodes without repeating the first → no shape.
  - `Multipolygon_keeps_its_hole_wound_the_other_way`: a relation (`natural=wood`) with:
    - an outer ring of 1 km made from two ways, the second reversed and listed first;
    - an inner square of 200 m.
    Result: one Forest shape with one hole; `SignedArea(Outer) > 0` and `SignedArea(Holes[0]) < 0`.
  - `Hole_goes_to_the_outer_ring_around_it`: two outer squares and one inner ring inside the second → the second shape has the hole, the first has none.
  - `Hole_outside_every_outer_ring_is_dropped` and `Chain_that_never_closes_is_dropped`: the broken part is gone, the rest is kept.
  - `Ring_with_a_missing_node_is_dropped`: a forest way that references a node not in the data → no shape.
  - `Areas_are_clipped_to_the_box`: a forest from x = −20 km to +20 km → all its points lie inside the clip box (Global Constraints); the area is > 0.
  - `Small_shapes_are_dropped`: a 9 × 9 m `landuse=grass` is dropped; a 3 × 3 m `building=yes` is kept; a 1 × 1 m building is dropped.
  - `Simplify_removes_points_on_a_straight_edge`: a 100 m square edge with 50 collinear points → 4 points.
  - `Rivers_and_streams_are_lines`: a `waterway=river` way becomes a River with its points; `waterway=stream` becomes a Stream; `waterway=ditch` gives nothing. A stream that leaves the box is cut at the box edge into the part inside.
  - `Areas_come_out_in_kind_order`: building, forest and farmland in that input order → Farmland, Forest, Building.
- [ ] **Step 2: Run** `dotnet test tests/AcEvoGps.Map.Tests --filter Background`. Expected: compile failure, as nothing exists yet.
- [ ] **Step 3: Implement** in `Background.cs`.
  - **Rings from closed ways:** take the way's own tags. Skip ways that have no area kind.
  - **Multipolygons:** use relations with `type=multipolygon`, taking the kind from the relation's tags.
    - Join the member ways of each role into rings: repeatedly append a way whose end node equals the chain's end, reversing it when needed.
    - A chain that does not close is dropped.
    - Each inner ring goes to the first outer ring that contains its first point (even-odd test).
  - **Then, for each ring:**
    1. project to map coordinates (`frame.ToMap`);
    2. clip to the box (Sutherland–Hodgman against its four sides);
    3. simplify with Douglas–Peucker on the closed ring;
    4. apply the drop rules;
    5. orient the ring (reverse it when its sign is wrong).
  - **Waterways:** clip polylines to the box, splitting where they leave and re-enter it, then simplify at 1.0 m.
- [ ] **Step 4: Run** `dotnet test`. Expected: all pass.
- [ ] **Step 5: Commit** "Map library: background areas and waterways from OSM".

### Task 3: Map file version 12

**Files:**
- Modify:
  - `src/AcEvoGps.Map/File/MapFileWriter.cs`, `src/AcEvoGps.Map/File/MapFileReader.cs`, `src/AcEvoGps.Map/File/MapContents.cs`
  - `src/AcEvoGps.App/MapStore.cs` (`MapFileVersion = 12`)
  - `src/AcEvoGps.App/MapData.cs` (`MapArea`, `Waterways`)
  - `tools/AcEvoMapTool/Program.cs` (`build` and `info`)
- Test:
  - `tests/AcEvoGps.Map.Tests/MapFileTests.cs`, `tests/AcEvoGps.Map.Tests/PackageTests.cs`
  - `tests/AcEvoGps.App.Tests/MapDataTests.cs`, `tests/AcEvoGps.App.Tests/MapStoreTests.cs`

**Interfaces:**
- Consumes: `BackgroundData` (Task 2).
- Produces:
  - `MapFileWriter.Write(Stream output, MapFrame frame, RoadGraph graph, SearchData search, BackgroundData background)`.
  - `MapContents.Areas: IReadOnlyList<AreaShape>`, `MapContents.Waterways: IReadOnlyList<Waterway>`.
  - In the App, `MapArea` becomes:
    ```
    public sealed class MapArea { public AreaKind Kind; public float[][] X = …, Z = …; /* [0] outer, then holes */ public float MinX, MinZ, MaxX, MaxZ; }
    ```
    The bounds come from the outer ring.
  - `MapData.Waterways: List<(WaterwayKind Kind, float[] X, float[] Z)>`.

- [ ] **Step 1: Write the failing tests.**
  - `Background_round_trips` (MapFileTests): write a graph with a Forest with one hole, a Building and a Stream; read it back. Kinds, ring point counts and coordinates match within 0.001 m, the hole stays attached to the forest, and the version is 12.
  - `Hole_before_any_outer_and_unknown_kinds_are_skipped`: hand-write a v12 areas section with records `0x83` first, then kind 12, then kind 3 → the reader returns one Forest with no holes.
  - `Version_11_is_refused`: the reader throws with "unsupported map version 11".
  - In PackageTests, change the `mapFileVersion` assertion to 12. In MapStoreTests, change the "newer" case to 13.
  - `Map_data_keeps_areas_and_waterways` (App MapDataTests): `MapData.Load` gives `Areas[0].X.Length == 2` for the forest with a hole, and one waterway.
- [ ] **Step 2: Run** `dotnet test`. Expected: the new tests FAIL; the changed version tests FAIL.
- [ ] **Step 3: Implement.**
  - The writer and reader follow the v12 layout in Global Constraints.
  - The writer refuses (`InvalidDataException`) a ring with more than 65 535 points; the builder has dropped those already.
  - Update every caller of `Write`. The fixture test passes `BackgroundData.Empty` until Task 5.
  - **The map tool:**
    - `build` runs `BackgroundBuilder.Build(osm, frame, b)`;
    - `info` prints `Areas: <n> (<per-kind counts>), holes <n>, waterways <n>`.
- [ ] **Step 4: Run** `dotnet test`. Expected: all pass except `Fixture_is_current`, which is regenerated in Task 5. If it fails here, regenerate it now with `ACEVO_WRITE_WEB_FIXTURE=1` (the bytes changed because the version changed). Rule it in the ledger.
- [ ] **Step 5: Build the real map package** (needed for the on-screen checks of Tasks 4, 7 and 8).
  1. **Fetch:** `dotnet run --project tools/AcEvoMapTool -- fetch --out data/osm/eifel.json`. Expected: "Fetching OSM data … from overpass-api.de" and a file larger than the old 13 MB one. `data/osm/` and `out/` are git-ignored and stay so.
  2. **Build and inspect:** `dotnet run --project tools/AcEvoMapTool -- build --osm data/osm/eifel.json --out out/acevomap.bin`, then `… info out/acevomap.bin`.
     - Expected: version 12.
     - The road and edge counts are the same as before, or within 1 %; if they changed, explain it in the ledger (the per-statement bbox can bring extra road nodes).
     - There are areas in every kind except, possibly, Commercial; holes > 0; waterways > 0.
  3. **Package:** `dotnet run --project tools/AcEvoMapTool -- package --map out/acevomap.bin --osm data/osm/eifel.json --version 2026.12.16-1 --out out/`.
     - Expected: the zip is under 6 MB.
     - If it is not, raise the building simplification to 0.5 m and the building minimum to 10 m² (and update the Global Constraints values and the Task 2 test, with a ruling).
     - If it is still not, stop and ask the owner.
- [ ] **Step 6: Commit** "Map file version 12: background areas and waterways".

### Task 4: Map styles in the Windows app

**Files:**
- Create: `src/AcEvoGps.App/MapStyle.cs` (palettes), `src/AcEvoGps.App/RingClip.cs`
- Modify:
  - `src/AcEvoGps.App/MapControl.cs`
  - `src/AcEvoGps.App/Services.cs` (`Config.MapStyle`)
  - `src/AcEvoGps.App/Screens.cs` (Settings)
  - wherever settings are applied after Save (`Palette` on the map control)
- Test: `tests/AcEvoGps.App.Tests/MapStyleTests.cs`, `tests/AcEvoGps.App.Tests/SettingsTests.cs`, `tests/AcEvoGps.App.Tests/MapControlTests.cs`

**Interfaces:**
- Consumes: `MapArea` and `MapData.Waterways` (Task 3).
- Produces:
  - `public sealed record MapPalette(string Bg, string Farmland, …, string Text, string Halo)`, with the key order of the table, holding hex strings.
  - `public static class MapStyles`:
    - `MapPalette Osm`, `MapPalette Dark`;
    - `MapPalette For(string style)`;
    - `IReadOnlyDictionary<string, string> Hex(MapPalette p)`, keyed by the table's names (`road0` … `casing3`).
  - `Config.MapStyle { get; set; }`, normalised to `osm` or `dark`.
  - `MapControl.Palette { get; set; }`, which redraws when set.
  - `RingClip.ClipBelow(IReadOnlyList<Point> ring, double yCut, List<Point> output)` keeps the part with `Y >= yCut` and cuts edges at `yCut`.

- [ ] **Step 1: Write the failing tests.**
  - `Palettes_hold_the_table_values`: for every key in both styles, `MapStyles.Hex` gives exactly the Global Constraints value.
  - `Unknown_style_reads_as_osm`: `For("x")` is `Osm`; `For("dark")` is `Dark`.
  - `Map_style_defaults_to_osm_and_survives_a_save`: in SettingsTests, a missing value gives `osm`; saving `dark` and loading again gives `dark`; `"Night"` reads as `osm`.
  - `Ring_is_cut_at_the_near_edge`: a 100 × 100 square from y = −50 to 50, cut at y = 0 → 4 points, all with Y ≥ 0 and two with Y == 0. A ring entirely above the cut gives 0 points; a ring entirely below gives the ring unchanged.
  - `Changing_the_palette_redraws_at_once` (STA, MapControlTests): a 200 × 200 `MapControl` with no map is measured, arranged and rendered into a `RenderTargetBitmap`.
    - The pixel at (5, 5) is #f2efe9.
    - After `Palette = MapStyles.Dark`, a second render gives #222836 there.
- [ ] **Step 2: Run** `dotnet test tests/AcEvoGps.App.Tests --filter "MapStyle|Settings|MapControl"`. Expected: FAIL to compile.
- [ ] **Step 3: Implement.**
  - **Brushes:** build them from the palette, cached per palette.
  - **The area pass** replaces the current one, including the `zoom > 0.4` gate:
    - for each kind 1–9, one `StreamGeometry` with `FillRule = FillRule.Nonzero` holding every ring of every area of that kind inside the radius;
    - skip an area when its outer bounds times `PxPerM` are under 2 px both ways;
    - when tilted, clip each ring in flat screen coordinates before `Warp`, with `ClipBelow`. `yCut` is found once per frame by bisecting the flat y over `[py − 20·H, py]` (30 steps) for the point where `Warp(px, y, …).Sc` reaches 0.28.
  - **Waterways:** drawn after the areas and before the roads, as `waterway`-coloured lines, 6 m or 2 m wide, at least 1.5 px or 1 px. Streams are drawn only when `PxPerM >= 0.25`.
  - **Everything else from the palette:**
    - the background `Bg`;
    - the road colours and casings;
    - the horizon fade (`hz`);
    - the town names, messages and attribution: `text` with a 1.5 px `halo` shadow.
  - **Settings:**
    - a "Map style" heading with two radio buttons, "OpenStreetMap" and "Dark";
    - on Save, `Config.MapStyle` is stored and `map.Palette = MapStyles.For(cfg.MapStyle)` is set. The same is set at start-up.
- [ ] **Step 4: Run** `dotnet test`. Expected: all pass.
- [ ] **Step 5: Check by eye.**
  1. Start the app with `--mapdata out\acevo-mapdata-2026.12.16-1.zip` (built in Task 3).
  2. Take a screenshot of each style in overview, north-up, over Adenau.
  3. Stop the app by its process id.
  The picture shows forest, fields and buildings under the roads, with the town name legible.
- [ ] **Step 6: Commit** "Windows app: OpenStreetMap and Dark map styles with the background".

### Task 5: The fixture carries the background and the palettes

**Files:**
- Modify: `tests/AcEvoGps.App.Tests/WebFixtureTests.cs`, `web/test/fixture/*` (regenerated)
- Test: `tests/AcEvoGps.App.Tests/WebFixtureTests.cs`

**Interfaces:**
- Consumes: `BackgroundBuilder.Build` (Task 2), `MapStyles.Hex` (Task 4).
- Produces new `expect.json` entries:
  - `"areas": [{ "kind": k, "rings": [n0, n1, …], "first": [x, z] }, …]`, in file order: the ring point counts, and the first point of the outer ring rounded to 0.01;
  - `"waterways": [{ "kind": k, "points": n }]`;
  - `"palettes": { "osm": {key: hex…}, "dark": {…} }`.

- [ ] **Step 1: Write the failing test.**
  - Add the following to `Network()`:
    - an `OsmBuilder.Relation` forest (`natural=wood`), an outer square of 600 m around (1500, −1500) with a hole of 100 m;
    - a `building=yes` square of 12 m at (−2950, 260);
    - a `natural=water` lake of 80 m at (2500, 1500);
    - a `waterway=stream` from (−1000, 1500) to (1000, 1500).
  - `Fixture_is_current` passes `BackgroundBuilder.Build(osm, OsmBuilder.Frame, new[] { 50.30, 6.85, 50.42, 7.05 })` to the writer.
  - `Expect` adds the three entries.
- [ ] **Step 2: Run** `dotnet test --filter Fixture_is_current`. Expected: FAIL with "The web fixture is out of date".
- [ ] **Step 3: Regenerate.** In PowerShell: `$env:ACEVO_WRITE_WEB_FIXTURE=1; dotnet test --filter Fixture_is_current; Remove-Item Env:ACEVO_WRITE_WEB_FIXTURE`.
- [ ] **Step 4: Run** `dotnet test`. Expected: all pass. The web tests that check v11 now fail; Task 6 fixes them. Note this in the ledger and don't commit a red web suite on its own: commit Task 5 together with Task 6.
- [ ] **Step 5:** No commit yet. Task 6 commits both.

### Task 6: The web app

**Files:**
- Modify: `web/mapdata.js`, `web/mapview.js`, `web/app.js` (Settings)
- Test: `web/test/mapdata.test.mjs`, `web/test/mapview.test.mjs`, `web/test/app.test.mjs`

**Interfaces:**
- Consumes: the v12 layout and `expect.json` (Task 5).
- Produces:
  - `m.areas = [{ kind, xs: Float32Array[], zs: Float32Array[], x0, x1, z0, z1 }]`, where ring 0 is the outer ring;
  - `m.waterways = [{ kind, xs, zs }]`;
  - in `mapview.js`, a top-level `const MAP_STYLES = { osm: {…}, dark: {…} }` holding the table's keys, which replaces `MAP_STYLE`;
  - `MapView.style` (a key into `MAP_STYLES`);
  - a top-level `function clipBelow(fx, fy, yCut)` returning `{ xs, ys }`.

- [ ] **Step 1: Write the failing tests.**
  - mapdata, `Background_matches_the_fixture`: `m.areas` kinds, ring point counts and first points (to 0.01) equal `expect.areas`; `m.waterways` equals `expect.waterways`.
  - mapdata: the version message test now expects 'This map file is version 11; this app reads version 12. Update the Windows app and reload.'
  - mapview, `Palettes_match_the_Windows_app`: `MAP_STYLES` deep-equals `expect.palettes`.
  - mapview, `Areas_are_filled_per_kind_in_order_with_holes_in_the_same_path`:
    - In overview over (1500, −1500), zoomed in, the frame's `fill` calls with an area colour come in kind order (Farmland … Building) and use the `osm` palette colours.
    - The forest's `fill` is called once, with `'nonzero'` or no rule.
    - Its path holds two `moveTo` calls, outer and hole.
  - mapview, `Style_switch_changes_background_roads_and_text_at_once`: set `mv.style = 'dark'` and draw → the first `fillRect` uses `#222836`, a road stroke uses `#466080`, and the attribution `fillText` uses `#dce2ec`. Set `'osm'` → `#f2efe9`, `#ffffff` and `#282830`.
  - mapview, `Tiny_shapes_are_skipped`: zoomed far out, the 12 m building is not drawn (no fill with `#d9d0c9`).
  - mapview, `Big_area_reaching_behind_the_camera_is_still_drawn_when_tilted`: with `mv.tilt = mv.tiltMax`, following at (1500, −1900) heading north, the forest's fill is still called.
  - mapview, `clipBelow_cuts_at_the_near_edge`: the same three cases as the C# `Ring_is_cut_at_the_near_edge`.
  - app, `Map_style_setting_is_saved_and_applied`: choosing "Dark" in Settings and saving stores `map_style` = `dark` and sets `mv.style`. A stored `x` reads as `osm`.
- [ ] **Step 2: Run** `node --test "web/test/*.test.mjs"`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement**, mirroring Task 4:
  - **Reading:** the reader accepts version 12 only and builds the rings and waterways.
  - **The area pass:** one path per kind, filled `'nonzero'`. It drops the `zoomFactor > 0.4` gate, skips tiny shapes, and clips each ring with `clipBelow` in flat coordinates when tilted, with `yCut` found by bisection on `this.warp`.
  - **Waterways** as in Task 4.
  - **The palette** drives the background, the road colours and casings (`this.colors` and `this.casings` come from the palette), the horizon gradient (built from the palette's `bg`), and the map text with its halo.
  - **Settings:** a "Map style" section with two radios, "OpenStreetMap" and "Dark", stored as `map_style`.
- [ ] **Step 4: Run** `node --test "web/test/*.test.mjs"` and `dotnet test`. Expected: all pass.
- [ ] **Step 5: Commit** Tasks 5 and 6 together: "Web app: OpenStreetMap and Dark map styles with the background (fixture v12)".

### Task 7: The Android app

**Files** (repo `C:\Users\User\ACEVO-GPS`; first `git switch -c plan-6-background` from `plan-5-android`):
- Create: `android/app/src/main/java/com/acevogps/RingClip.kt`, `android/app/src/test/java/com/acevogps/RingClipTest.kt`
- Modify:
  - `MapData.kt` (v12, `MapArea`, waterways)
  - `MapStyle.kt` (palettes)
  - `MapView.kt` (area pass, waterways, palette)
  - `MainActivity.kt` (the Settings "Map style" radios, prefs `map_style`)
  - `web/` (by `sync-web.ps1`)
- Test: `MapDataTest.kt`, `FixtureTest.kt`, `MapStyleTest.kt`, `RingClipTest.kt`

**Interfaces:**
- Consumes: `web/test/fixture/expect.json` (Task 5), synced.
- Produces:
  - `class MapArea(val kind: Int, val xs: Array<FloatArray>, val zs: Array<FloatArray>)`, with `minX` etc. computed from the outer ring;
  - `class MapWaterway(val kind: Int, val xs: FloatArray, val zs: FloatArray)`;
  - `MapStyle`:
    - `MapStyle.palette(style: String): Map<String, Int>`, with colours as ARGB ints;
    - `MapStyle.hex(style: String): Map<String, String>`;
    - `MapStyle.STYLES = listOf("osm", "dark")`;
  - `MapView.style: String`, which invalidates the view when set;
  - `RingClip.clipBelow(xs: FloatArray, ys: FloatArray, n: Int, yCut: Float, outX: FloatArray, outY: FloatArray): Int`. The output arrays hold at least 2n points.

- [ ] **Step 1: Sync and write the failing tests.**
  - Run `.\sync-web.ps1`.
  - **FixtureTest**, `backgroundMatchesTheFixture`: the areas and waterways equal `expect.json`, the same checks as the web test.
  - **MapStyleTest**, `palettesMatchTheWindowsApp`: `MapStyle.hex("osm")` and `hex("dark")` equal `expect.palettes`. Also `unknownStyleReadsAsOsm`.
  - **MapDataTest**: the version message now says "this app reads version 12".
  - **RingClipTest**: the same three cases as the C# test.
- [ ] **Step 2: Run** `gradle -p android testDebugUnitTest --console=plain`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement**, mirroring Task 4:
  - **The area pass:** one `Path` per kind, with `FillType.WINDING` (the holes' opposite winding cuts them out). It skips tiny shapes and clips when tilted with `RingClip`, finding `yCut` by bisection on `proj`'s scale. The `zoomFactor > 0.4f` gate goes.
  - **Waterways** as in Task 4.
  - **The palette** drives `canvas.drawColor`, the road and casing colours, the horizon gradient, and the map text with its halo.
  - **Settings:** a "Map style" radio pair stored as `map_style`; setting it updates `mapView.style` at once.
- [ ] **Step 4: Run** `gradle -p android testDebugUnitTest assembleDebug --console=plain` and `.\sync-web.ps1 -Check`. Expected: all pass, and "web/ matches".
- [ ] **Step 5: Check by eye on the emulator.**
  1. Start AVD `clustertab`.
  2. Install the debug APK.
  3. Start the Windows app with the Task 3 package.
  4. Download the map in the Android app.
  5. Take screenshots of both styles.
  6. Stop the emulator and the app by their task ids.
- [ ] **Step 6: Commit** "Android: OpenStreetMap and Dark map styles with the background".

### Task 8: Measure and record

**Files:**
- Modify: `docs/findings/map-build.md`, `README.md` (Features), `docs/release-checklist.md` (map package version)

- [ ] **Step 1: Measure a frame.**
  1. Start the Windows app with `--mapdata out\acevo-mapdata-2026.12.16-1.zip`.
  2. Open `http://localhost:31388/` in the built-in browser.
  3. Over Adenau, zoomed in and zoomed out, time `mv.draw()` 20 times with `performance.now()`.
  4. Stop the app by its process id.
  - Expected: the median is under 16 ms in both views. If it is not, record it and treat it as a finding for the final review.
- [ ] **Step 2: Record.**
  - In `map-build.md`, add a "Background (plan 6)" section: per-kind counts from `info`, the package size before (157 KB) and after, and the frame times.
  - In `README.md`, under Features, add "OpenStreetMap-style map with forests, fields, water and buildings, or a Dark style (Settings > Map style)".
  - In the release checklist, the map package to ship becomes `2026.12.16-1`.
- [ ] **Step 3: Run** `dotnet test` and `node --test "web/test/*.test.mjs"`. Expected: all pass.
- [ ] **Step 4: Commit** "Background: measured frame times, findings and README".

### Task 9: The owner's icon and a blue top bar (added 2026-12-16 at the owner's request)

**Files:**
- Modify: `src/AcEvoGps.App/MainWindow.cs` (banner and "then" box), `web/index.html` (`#banner`, `#bThen`), Android `TurnBanner.kt` (`bg`, `thenBg`)
- Icons (only once the owner has saved the picture to disk): `tools/make-icon.ps1 -Source <file> -AndroidRepo ..\ACEVO-GPS` regenerates `src/AcEvoGps.App/Assets/app.ico` and `icon-512.png`, the web icons and the Android launcher icons
- Test: `tests/AcEvoGps.App.Tests/ReleaseFilesTests.cs`, `web/test/shell.test.mjs`, Android `MapStyleTest.kt`

**Rules:**
- The top bar (turn banner) and the "then" box become #113096, keeping their current opacity: 240/255 on Windows, .94 on the web, 235/255 on Android.
- The map's next-turn marker keeps its green: the owner asked for the top bar only.
- The owner's picture is used as it is, a square image with its own rounded frame.

- [ ] **Step 1: Write the failing tests.**
  - `Top_bar_is_blue`, in C#: the reflection or text check that ReleaseFilesTests already uses for files. The `MainWindow.cs` source contains `Color.FromArgb(240, 0x11, 0x30, 0x96)` twice and no `240, 18, 92, 58`.
  - `Top_bar_is_blue`, on the web: in `index.html`, `#banner` and `#bThen` have `background:rgba(17,48,150,.94)`.
  - `topBarIsBlue`, on Android: `TurnBanner.BAR` == `Color.argb(235, 17, 48, 150)`. Make the colour a `const val BAR: Int` in the companion object so that the JVM test can read it.
- [ ] **Step 2: Run the three suites.** Expected: the three new tests FAIL.
- [ ] **Step 3: Change the colours.** Then sync the web app to the Android repo.
- [ ] **Step 4: Run the three suites and `sync-web -Check`.** Expected: all pass.
- [ ] **Step 5: Icons.** Run when the file is available:
  1. `powershell -File tools/make-icon.ps1 -Source <file> -AndroidRepo ..\ACEVO-GPS`.
  2. Check the 16, 32 and 256 px frames and the Android launcher icon by eye.
  3. Run the suites again.
  - If the file is not available, record it in the ledger as left for the owner. That leaves Step 5 open, and it does not block the commit.
- [ ] **Step 6: Commit** in each repo: "Blue top bar (#113096)" and, if done, "The owner's app icon".
