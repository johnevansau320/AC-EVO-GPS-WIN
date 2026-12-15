# Map data files

| File | What it is |
|---|---|
| `playable-area.json` | The free-roam area as a lat/lon polygon: `{ "provisional": bool, "note": "...", "polygon": [[lat, lon], ...] }`. Roads are clipped to it. **Provisional** (the extract's bounding box) until the real outline is traced from the game; the map tool warns while it is. |
| `not-drivable.json` | Roads inside the area that the game does not let you drive: `[ { "wayId": 123, "lat": 50.3, "lon": 6.9, "note": "barrier in game" } ]`. Matched by OSM way id; if an OSM edit renumbers the way, by any road passing within 15 m of the point. |
| `osm/` | The Overpass extract (`AcEvoMapTool fetch`). Not committed: fetch it again to rebuild. |

Rebuild: see "Map data" in the top-level README. The extract and every map built from it are
© OpenStreetMap contributors, under the Open Database License (ODbL); a package must keep `ATTRIBUTION.txt`, and the apps show the
attribution on the map.
