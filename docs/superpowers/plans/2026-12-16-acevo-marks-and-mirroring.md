# Marked-road signs and PC-to-tablet trip mirroring

The owner's choices (2026-12-16):
- Both kinds of marked road get a sign on the map: a red no-entry sign for "Not drivable in the game", and an amber "!" sign for "Avoid road here".
- Trips are mirrored one way, from the PC to the tablet and the web app. When a trip is planned, started, changed or ended on the PC, the clients follow it. A trip planned on the tablet stays there until the PC's trip changes.
- Roads marked on the PC are also avoided, and signed, on the clients while they are connected. The clients' own marks are kept.

## Shared state (Windows)
- `GET /api/shared` returns `{"rev":"<hash>","trip":null|{"dest":{x,z,name},"stops":[{x,z,name}],"mode":"FASTEST"},"notDrivable":[{wayId,x,z}],"avoid":[{x,z}]}`.
- `rev` is a hash of the rest, so it changes exactly when the content does.
- Built by `SharedState.Json(...)` and refreshed on the UI thread every 500 ms. The server reads the last string.

## Clients (web, Android)
- Poll `/api/shared` every 2 s while connected. Act only when `rev` changes. On the first answer, act as if `rev` changed.
- **Trip:**
  - The PC has a trip and the destination is new: set the PC's mode, then route to the destination with its stops, announced.
  - The PC has a trip and the destination is the same: the stops or mode changed (for example a waypoint was reached), so take them silently and reroute.
  - The PC's trip is null and the client's trip is the mirrored one: cancel it.
  - Without a car position, keep the trip pending until one comes.
- **Marks:** the router blocks the union of the client's own marks and the PC's. The signs show both.

## Signs (all three)
- One list of `(x, z, kind)`: kind 0 is not drivable, kind 1 is avoid.
- A not-drivable sign sits at the marked point: lat/lon converted to the map frame, or x/z from the PC.
- An avoid sign sits at the avoid point.
- Signs are drawn like POI icons: they scale with depth when tilted and are hidden where the scale is < 0.3.
