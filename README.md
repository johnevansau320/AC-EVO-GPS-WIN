# AC EVO GPS for Windows

Turn-by-turn satnav for the free-roam map of **Assetto Corsa EVO** (the Eifel region around the Nürburgring), built the same way as
[ETS2-ATS GPS](https://github.com/johnevansau320/ETS2-ATS-GPS-Win): a Windows app on the gaming PC that reads the car's live position,
with an Android app and a web app on the same network. Licensed under GPL-3.0 (see LICENSE).

Work in progress. So far: the telemetry library (`src/AcEvoGps.Telemetry`) that reads AC EVO's shared memory read-only, the map
library and map tool (`src/AcEvoGps.Map`, `tools/AcEvoMapTool`), and the Windows app (`src/AcEvoGps.App`). Design and plans are in
`docs/superpowers/`.

Build and test (needs the .NET 8 SDK):

```
dotnet build
dotnet test
```

## Windows app

The app (`src/AcEvoGps.App`, a WPF app for Windows 10 1809 or newer) is a port of the ETS2-ATS GPS Windows app, cut down to what free
roam needs: search, routing, voice guidance, waypoints, saved and planned trips, and a built-in server for the phone and web apps
(port 31388). Run it with:

```
dotnet run --project src/AcEvoGps.App
```

Settings live in `%APPDATA%\ACEVO-GPS`.

## Web app

The Windows app serves the web version (`web/`, plain browser scripts, no build step) on the same port. On an iPad or any other
device on the same network, open `http://<PC address>:31388/` (the Windows app shows the address), then use Share > Add to Home
Screen for a full-screen app. It needs Safari / iPadOS 16.4 or later, or a current Chrome, Edge or Firefox.

It works like the Windows app: search for an address, street, town or place, tap Nordschleife to drive to the Touristenfahrten
entry, plan trips without the game, and mark roads the game lacks as "not drivable" (long-press the map; Settings exports the
list). Settings and trips stay in the browser. When the Windows app installs a newer map, the page loads it within a minute and
takes an active route on to the same place. Trip files (`*.acevotrip`) move freely between the Windows app, the web app and the
Android app. Its tests run with Node 22 or newer:

```
node --test "web/test/*.test.mjs"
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
