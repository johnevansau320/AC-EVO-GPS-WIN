'use strict';
/* Telemetry from the Windows app's /api/telemetry (the AC EVO car), and the motion filter. */

const CAR_STATUSES = ['driving', 'notRunning', 'inMenus', 'notFreeRoam', 'paused', 'noCalibration'];

/** The car state from the telemetry JSON (src/AcEvoGps.App/TelemetryJson.cs). Anything missing reads as "not running", never NaN. */
function parseCarState(j) {
  const num = (o, k) => (o && typeof o[k] === 'number' && Number.isFinite(o[k]) ? o[k] : 0);
  j = j && typeof j === 'object' ? j : {};
  const game = j.game || {}, car = j.truck || {}, pl = car.placement || {}, nav = j.navigation || {};
  const connected = game.connected === true;
  return {
    connected, paused: game.paused === true,
    status: CAR_STATUSES.includes(game.status) ? game.status : 'notRunning',
    hasPosition: connected,
    x: num(pl, 'x'), y: num(pl, 'y'), z: num(pl, 'z'), reportedHeadingDeg: num(pl, 'heading'),
    speedKmh: num(car, 'speed'), speedLimitKmh: Math.round(num(nav, 'speedLimit')),
  };
}

/** The status line (MainWindow.StatusText): what the game is doing, or the place while driving. */
function statusText(status, place) {
  switch (status) {
    case 'notRunning': return 'AC EVO not running';
    case 'inMenus': return 'In the menus';
    case 'notFreeRoam': return 'Not in free roam';
    case 'paused': return 'Paused';
    case 'noCalibration': return 'No calibration — position unknown';
    default: return place;
  }
}

/** Why there is no car position, for the toasts of actions that need one (MainWindow.NoPositionText). */
function noPositionText(status) {
  if (status === 'noCalibration') return "No calibration for the game yet, so the car's position is unknown (Trips > Plan a trip works without it)";
  if (!status || status === 'notRunning') return 'AC EVO not running - start free roam (Trips > Plan a trip works without the game)';
  return 'No car position yet - drive in free roam (Trips > Plan a trip works without the game)';
}

/** Polls the Windows app's /api/telemetry. A 503 is the app saying AC EVO is not running; no answer at all is reported as text. */
class TelemetryClient {
  constructor(onState, onStatus) {
    this.onState = onState; this.onStatus = onStatus;
    this.running = false; this.failures = 0;
  }
  start() { if (this.running) return; this.running = true; this.poll(); }
  stop() { this.running = false; }
  async poll() {
    while (this.running) {
      let delay = 150;
      try {
        const ctl = new AbortController();
        const to = setTimeout(() => ctl.abort(), 2500);
        const r = await fetch('/api/telemetry', { cache: 'no-store', signal: ctl.signal });
        clearTimeout(to);
        if (r.status === 503) this.onState(parseCarState({}));
        else if (!r.ok) throw new Error('HTTP ' + r.status);
        else this.onState(parseCarState(await r.json()));
        this.failures = 0;
      } catch (e) {
        this.failures++;
        this.onStatus("Can't reach AC EVO GPS on the PC - retrying");
        delay = this.failures < 5 ? 700 : 2000;
      }
      await new Promise((res) => setTimeout(res, delay));
    }
  }
}

/** Steady position, heading and speed from the noisy stream. */
class MotionFilter {
  constructor() {
    this.x = 0; this.z = 0; this.bearing = 0; this.speedMps = 0;
    this.lastT = 0; this.vx = 0; this.vz = 0; this.haveFix = false; this.maxReported = 0;
    this.travelled = 0;
  }
  reportedBearing(h) {
    if (h > this.maxReported) this.maxReported = h;
    const deg = this.maxReported <= 1.0001 ? h * 360 : h;
    return ((360 - deg) % 360) * Math.PI / 180; // the heading is a fraction of a turn: 0 = north, counter-clockwise
  }
  blend(a, b, k) { return a + angleDiff(b, a) * k; }
  update(s, nowMs) {
    if (!s.connected) return;
    if (!this.haveFix || Math.hypot(s.x - this.x, s.z - this.z) > 400) { // first fix or teleport
      this.x = s.x; this.z = s.z; this.haveFix = true; this.lastT = nowMs; this.vx = 0; this.vz = 0;
      this.bearing = this.reportedBearing(s.reportedHeadingDeg);
      return;
    }
    const dt = (nowMs - this.lastT) / 1000;
    const dx = s.x - this.x, dz = s.z - this.z, moved = Math.hypot(dx, dz);
    if (moved < 0.01) {
      if (dt > 0.8) {
        this.vx = 0; this.vz = 0; this.speedMps = 0;
        this.bearing = this.blend(this.bearing, this.reportedBearing(s.reportedHeadingDeg), 0.1);
        this.lastT = nowMs;
      }
      return;
    }
    if (dt < 0.02) return;
    this.vx += (dx / dt - this.vx) * 0.5; this.vz += (dz / dt - this.vz) * 0.5;
    this.speedMps = Math.hypot(this.vx, this.vz);
    if (moved > 0.4 && moved / dt > 1.5) this.bearing = this.blend(this.bearing, Math.atan2(dx, -dz), 0.35);
    this.x = s.x; this.z = s.z; this.lastT = nowMs;
    this.travelled += moved;
  }
  predicted(nowMs) {
    const dt = Math.min(0.4, Math.max(0, (nowMs - this.lastT) / 1000));
    return [this.x + this.vx * dt, this.z + this.vz * dt];
  }
}
