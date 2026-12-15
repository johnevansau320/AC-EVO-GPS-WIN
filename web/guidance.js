'use strict';
/* When route guidance runs: the Nordschleife detector and the gate (ports of src/AcEvoGps.App/RacewayDetector.cs and GuidanceGate.cs). */

/**
 * Is the car on the Nordschleife (or its pit lanes)? True within 12 m of a raceway line when no road the router knows is as close
 * (2 m margin): a car on a road beside or across the circuit is on the road, a car on the circuit beside a service road is on the circuit.
 */
class RacewayDetector {
  constructor(map, router) {
    this.map = map; this.router = router;
    const near = RacewayDetector.NEAR_M;
    this.boxes = map.racewayX.map((xs, i) => {
      const zs = map.racewayZ[i];
      let minX = Infinity, maxX = -Infinity, minZ = Infinity, maxZ = -Infinity;
      for (let k = 0; k < xs.length; k++) { minX = Math.min(minX, xs[k]); maxX = Math.max(maxX, xs[k]); minZ = Math.min(minZ, zs[k]); maxZ = Math.max(maxZ, zs[k]); }
      return { minX: minX - near, minZ: minZ - near, maxX: maxX + near, maxZ: maxZ + near };
    });
  }

  onRaceway(x, z) {
    const d = this.racewayDistance(x, z);
    if (d > RacewayDetector.NEAR_M) return false;
    const road = this.router.snap(x, z, null, d + RacewayDetector.ROAD_MARGIN_M + 0.01);
    return !road || road.dist > d + RacewayDetector.ROAD_MARGIN_M;
  }

  /** Distance to the nearest raceway line, or infinity when none is within 12 m. */
  racewayDistance(x, z) {
    let best = Infinity;
    const m = this.map;
    for (let l = 0; l < this.boxes.length; l++) {
      const b = this.boxes[l];
      if (x < b.minX || x > b.maxX || z < b.minZ || z > b.maxZ) continue;
      const xs = m.racewayX[l], zs = m.racewayZ[l];
      for (let i = 0; i + 1 < xs.length; i++) {
        const dx = xs[i + 1] - xs[i], dz = zs[i + 1] - zs[i], l2 = dx * dx + dz * dz;
        const t = l2 > 1e-6 ? Math.min(1, Math.max(0, ((x - xs[i]) * dx + (z - zs[i]) * dz) / l2)) : 0;
        best = Math.min(best, Math.hypot(x - (xs[i] + dx * t), z - (zs[i] + dz * t)));
      }
    }
    return best;
  }
}
RacewayDetector.NEAR_M = 12;
RacewayDetector.ROAD_MARGIN_M = 2;

/**
 * Decides whether route guidance runs: 'guide', or 'hold' (the route stays, no prompts, no off-route counting) while the game is not giving a
 * driving position, or 'onRaceway' while the car is on the Nordschleife and for 3 s after it leaves, so a lap is never treated as being off route.
 */
class GuidanceGate {
  constructor() { this.racewayUntil = -Infinity; }
  update(status, onRaceway, nowMs) {
    if (status !== 'driving') return 'hold';
    if (onRaceway) this.racewayUntil = nowMs + GuidanceGate.RACEWAY_GRACE_MS;
    return nowMs < this.racewayUntil ? 'onRaceway' : 'guide';
  }
}
GuidanceGate.RACEWAY_GRACE_MS = 3000;
