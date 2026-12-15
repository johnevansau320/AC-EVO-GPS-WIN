# AC EVO GPS for Windows

Turn-by-turn satnav for the free-roam map of **Assetto Corsa EVO** (the Eifel region around the Nürburgring), built the same way as
[ETS2-ATS GPS](https://github.com/johnevansau320/ETS2-ATS-GPS-Win): a Windows app on the gaming PC that reads the car's live position,
with an Android app and a web app on the same network. Licensed under GPL-3.0 (see LICENSE).

Work in progress. So far: the telemetry library (`src/AcEvoGps.Telemetry`) that reads AC EVO's shared memory read-only, and developer tools
in `tools/`. Design and plans are in `docs/superpowers/`.

Build and test (needs the .NET 8 SDK):

```
dotnet build
dotnet test
```

## Map data

The map is built from OpenStreetMap by `tools/AcEvoMapTool` (maintainer only; the apps download the finished package):

```
dotnet run --project tools/AcEvoMapTool -- fetch --out data/osm/eifel.json
dotnet run --project tools/AcEvoMapTool -- build --osm data/osm/eifel.json --out out/acevomap.bin
dotnet run --project tools/AcEvoMapTool -- info out/acevomap.bin
dotnet run --project tools/AcEvoMapTool -- package --map out/acevomap.bin --osm data/osm/eifel.json --version 2026.12.15-1 --out out/
```

`fetch` downloads one extract from the Overpass API (it is not committed); `package` makes `acevo-mapdata-<version>.zip` with the map,
a manifest, the playable area, the not-drivable list, `calibration.json` when given with `--calibration`, and the attribution.
See `data/README.md` for the data files.

Map data © OpenStreetMap contributors, available under the Open Database License (ODbL): https://www.openstreetmap.org/copyright

Not in the map yet (later plans): lane arrows from `turn:lanes`, bridge heights, landuse areas. The playable area is still a
provisional rectangle.
