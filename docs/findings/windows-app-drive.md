# First drive with the Windows app

**Status: not driven yet.** This page is the check list for the owner's first in-game drive (plan 3, Task 11). The results
sections are empty until that drive happens; nothing here was measured yet.

## Before the drive

1. Build the app (`dotnet build src/AcEvoGps.App`) and start it with the map package:
   `AcEvoGps.exe --mapdata out\acevo-mapdata-2026.12.15-1.zip`
2. The package has **no calibration** (`hasCalibration: false`; the plan 1 marker drive has not been done), so the
   position comes from calibration points taken in the app:
   - Settings → Developer tools → on, Save.
   - In AC EVO free roam, park at each spot below, right-click that exact spot on the app's map and choose
     **Calibration point here**. From the third point on the app fits and shows "Calibration: n points, RMS x m".
     - the Adenau church (St. Johannes der Täufer)
     - the Nürburg castle car park
     - the Döttinger Höhe entry to the Touristenfahrten car park
     - a junction in Quiddelbach
   - Optional: Settings → Developer tools → Record drive, and "Show driven traces" afterwards to see where the
     drive ran against the OSM roads.
3. On the phone or another PC's browser, open `http://<this PC's address>:31388/info`: it should answer with
   `"name":"acevo-gps"` and the map version.

## Check list

| Check | Expected | Result |
|---|---|---|
| Status: game closed → menus → free roam | "AC EVO not running" → "In the menus" → the town name | |
| Car marker while driving | on the road, within a lane width; heading-up map turns the right way | |
| Search "Hauptstraße, Adenau" → route | voice prompts name roads ("turn left onto B 257 towards …"), turn bar and then-turn box | |
| Leave the route on purpose | "Recalculating" once, then a new route | |
| Nordschleife button | route ends at the Touristenfahrten entry | |
| Drive onto the circuit | status "On the Nordschleife", no prompts, no rerouting | |
| "Not drivable in the game" on a road gated in the game | the route avoids that road | |
| Speed-limit sign | shown only where OSM has a limit | |

## Results

- Calibration RMS:
- Typical marker offset from the road:
- Problems found:
- Roads that differ from OSM (gated, missing, extra):
