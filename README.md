# AC EVO GPS for Windows

Turn-by-turn satnav for the free-roam map of **Assetto Corsa EVO**, the Eifel around the Nürburgring. The Windows app runs on the
gaming PC, reads where your car is from the game and guides you with a map and voice. A phone, tablet or browser on the same
network can show the same satnav.

> Unofficial fan project. It is not made, endorsed or supported by Kunos Simulazioni, 505 Games or the Nürburgring. It only reads
> the game's shared memory (read-only) and changes nothing in the game.

## Download and install

1. Download `AcEvoGpsSetup-1.0.0.exe` from [Releases](https://github.com/johnevansau320/AC-EVO-GPS-WIN/releases).
2. Run it. Windows SmartScreen may warn about an unknown publisher (the installer is not code-signed): click **More info**, then
   **Run anyway**. It installs for your Windows user only, without administrator rights, under
   `%LOCALAPPDATA%\Programs\AC EVO GPS`, with the map included.
3. On the first start Windows Firewall asks whether AC EVO GPS may use the network. Allow **private networks**: the app serves the
   phone, tablet and browser apps on port 31388. Without it only the PC itself can see the satnav.

Start AC EVO GPS, then start AC EVO and drive in free roam. The map follows your car; search for a place and drive.

## What it does

- **Search** for an address, street, town or place in the free-roam area, or tap **Nordschleife** for the Touristenfahrten entry.
  The Nordschleife is a destination only: routes never run along the circuit.
- **Routes** Fastest or Scenic, with turn-by-turn guidance, voice, road names, junction and roundabout instructions and speed
  limits. Guidance pauses while you are on the circuit and while the game is paused.
- **OpenStreetMap-style map** with forests, fields, water and buildings, or a **Dark** style (Settings > Map style).
- **Trips**: waypoints, saved trips, and a planner that works without the game. Trip files (`*.acevotrip`) move freely between the
  Windows app, the Android app and the web app.
- **Phone, tablet and browser**: the [Android app](https://github.com/johnevansau320/AC-EVO-GPS-ANDROID) and the web app connect to this
  app over your network. For the web app open `http://<PC address>:31388/` (the Windows app shows the address) on an iPad or any
  device; on iPad use Share > Add to Home Screen for a full-screen app (Safari / iPadOS 16.4 or later, or a current Chrome, Edge or
  Firefox). A trip started on the PC appears on them within seconds, and roads marked on the PC are avoided there too.

## Map updates

The map comes from OpenStreetMap. Settings > Map data > **Check now** looks for newer map data on this project's releases;
**Download and install** installs it, and the phone, tablet and browser apps load it within a minute (an active route carries on
to the same place). **Install from file…** installs a downloaded `acevo-mapdata-<version>.zip`.

## Roads the game does not have

The game's Eifel is not the real one: some roads in OpenStreetMap are missing or closed in the game. Right-click (or long-press in
the phone and browser apps) such a road on the map and choose **Not drivable in the game**; routes never use it again. To get it
fixed for everyone, export the list (Settings > Export, which saves `not-drivable.json`) and attach the file to a new
[issue](https://github.com/johnevansau320/AC-EVO-GPS-WIN/issues) with a few words about where it is.

## Building from source

Needs the .NET 8 SDK (and Node 22 or newer for the web tests).

```
dotnet build
dotnet test
node --test "web/test/*.test.mjs"
dotnet run --project src/AcEvoGps.App
```

`build.ps1` makes one self-contained `publish\AcEvoGps.exe`; `build-installer.ps1` (needs Inno Setup 6) makes
`installer\Output\AcEvoGpsSetup-<version>.exe` with the newest `out\acevo-mapdata-*.zip` bundled. `tools\make-icon.ps1` remakes the
icons (`-Source <picture>` to use your own artwork; `-Crop <px>` trims a margin around it and `-Round <fraction>` makes the corners transparent). Settings live in `%APPDATA%\ACEVO-GPS`. Design and plans are in
`docs/superpowers/`; the release steps are in `docs/release-checklist.md`.

## Map data (maintainer)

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

## Support

Questions, problems or ideas? Use the [contact form](https://johnevansau.com/#contact) and I'll reply by email.

This app is free and stays free. If it's made your drives better and you'd like to say thanks, you can [buy me a coffee](https://buymeacoffee.com/johnevansau320). More apps and mods: [johnevansau.com](https://johnevansau.com).

## Attribution and licence

Map data © OpenStreetMap contributors, available under the Open Database License (ODbL): https://www.openstreetmap.org/copyright

AC EVO GPS is licensed under the GNU General Public License v3.0 (see LICENSE). Assetto Corsa EVO is a trademark of its owners; it
is named here only to say which game this works with.
