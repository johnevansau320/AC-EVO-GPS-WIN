# Telemetry probe findings (Task 3 gate)

Date: 2026-12-15. Owner's free-roam session, logs `recordings/probe-2026-12-15_102854.log` and `probe-2026-12-15_104554.log`
(not committed; recordings are git-ignored).

**Gate: PASSED.** AC EVO publishes the player's live position in free roam.

| Question | Answer |
|---|---|
| Position filled in free roam? | Yes. `status` = Live(2) while driving, Pause(3) in the pause menu, Off(0) in menus/loading. |
| Session fields | `sm_version` = `1.0`, `ac_evo_version` = `0.10.1`, `session` = Cruise(3), `track` = `Eifel`, `track_configuration` = `Freeroam`. |
| Free-roam detection | `track == "Eifel" && track_configuration == "Freeroam"` (session Cruise). |
| Static lat/lon | Both 0.0 in free roam: not usable for anything. |
| Units | Metres. Horizontal distance moved vs speed × time: ratio 1.000 (359 m) and 0.999 (580 m). `|velocity|` × 3.6 = `speedKmh` (ratio 1.000). |
| Axes | X and Z are horizontal; Y is height (547–573 m seen, plausible Eifel altitudes). Game plane for the map = (X, Z), as the calibration assumes (`gameAxes: "xz"`). |
| Positions seen | X 3976–4817, Z 4351–4825 (one small area of the map). |
| `heading` (physics @208) | Radians, zero along +Z, increasing towards −X: `heading = atan2(-vx, vz)`. Matches the direction of travel within 3.8° for 90% of 808 moving samples (the rest is slip angle). |
| Player in graphics `car_coordinates` | The scan found the player's position at graphics offset **3124** (three consecutive scans while driving). Not needed (the tyre contact points work), kept as a cross-check. |
| Process name | `AssettoCorsaEVO` (the probe stayed attached for minutes with the 1 s process check). |

Nothing in `EvoLayout` needed correcting.
