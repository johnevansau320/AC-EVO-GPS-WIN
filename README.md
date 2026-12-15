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
