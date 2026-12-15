# First Eifel map build (plan 2, Task 7)

2026-12-15, `AcEvoMapTool` 0.2.0, bbox 50.30, 6.85, 50.42, 7.05, provisional playable area (= the bbox), empty not-drivable list.

**Extract** (Overpass, OSM data as of 2026-12-15 01:04 UTC): 106,202 nodes, 10,669 ways, 12.6 MB JSON.
Highway ways by type (top): track 3170, service 1189, residential 662, path 447, primary 216, tertiary 205, footway 185,
raceway 104, secondary 93, steps 66, unclassified 61, primary_link 15, living_street 7, secondary_link 4.

**Build**

| | |
|---|---|
| Ways kept / outside the area / raceway | 1,695 / 7 / 104 |
| Graph | 2,128 nodes, 2,508 edges, 321.0 km of road, 6 roundabouts |
| One-way edges / with a tagged speed limit | 171 / 748 |
| Edges dropped as disconnected | 47 (1.8 % — private-road islands whose only link was dropped, and fragments cut by the bbox) |
| Towns | 45, among them Adenau, Nürburg, Quiddelbach, Döttinger Höhe |
| Addresses | 4,685 (211 on Hauptstraße, Adenau) |
| Places | 131: 1 Nordschleife, 8 fuel, 64 named parking, 58 named (viewpoints, restaurants, hotels...) |
| Road labels | 61 |
| Raceway lines | 104 (1,788 points), drawn only |
| `acevomap.bin` | 153 KB (target < 2 MB) |
| Map origin (UTM 32N) | E 354000, N 5581000 |

The Nordschleife place reads back at map (1296.6, 1891.8) = 50.3462586, 6.9661708: OSM node 64685984 exactly.

Package `acevo-mapdata-2026.12.15-1.zip` (154 KB): `hasCalibration: false` (the marker drive has not happened yet),
`playableAreaProvisional: true`.

**Before release:** replace the provisional playable area with the real free-roam outline (towns outside it will then drop out of
search), fill `not-drivable.json` from test drives, and package again with `calibration.json`.

After the final review's fix pass (access tags that admit only farm, forestry or delivery vehicles now close a road to cars;
`motorway_link` is one-way by default; tagged speeds are at least 5 km/h): one more way dropped, numbers above updated.
