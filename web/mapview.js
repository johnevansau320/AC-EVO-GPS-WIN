'use strict';
/* Heading-up road map on a canvas: roads, route, waypoints, POIs, next-maneuver marker and the car.
 * Drag to look around (Recentre returns), pinch or +/- to zoom, long-press to pick a point. */

/** The two map styles (Settings > Map style). The Windows and Android apps hold the same values: the C#-written fixture checks them. */
const MAP_STYLES = {
  osm: {
    bg: '#f2efe9', farmland: '#eef0d5', grass: '#cdebb0', forest: '#add19e', residential: '#e0dfdf', commercial: '#f2dad9', industrial: '#ebdbe8',
    parking: '#eeeeee', water: '#aad3df', building: '#d9d0c9', waterway: '#aad3df', road0: '#ffffff', casing0: '#b0b0b0', road1: '#fcd6a4',
    casing1: '#c08a40', road2: '#e892a2', casing2: '#c0506a', road3: '#ffffff', casing3: '#b0b0b0', text: '#282830', halo: '#ffffff',
  },
  dark: {
    bg: '#222836', farmland: '#283040', grass: '#2a3a3a', forest: '#24382f', residential: '#30374a', commercial: '#3a3446', industrial: '#34344a',
    parking: '#38404f', water: '#1d4560', building: '#424a5c', waterway: '#2a5a7a', road0: '#466080', casing0: '#1a202c', road1: '#547296',
    casing1: '#1a202c', road2: '#ecbe5a', casing2: '#785418', road3: '#405876', casing3: '#1a202c', text: '#dce2ec', halo: '#0a0c14',
  },
};
/** Area kinds 1..9 (the map file's values; also the draw order) to palette keys. */
const AREA_KEYS = [null, 'farmland', 'grass', 'forest', 'residential', 'commercial', 'industrial', 'parking', 'water', 'building'];
/** The order areas are filled in: land use first, then the fields, parks and woods it encloses, then parking, water and buildings (as the Windows app). */
const AREA_ORDER = [4, 5, 6, 1, 2, 3, 7, 8, 9];
/** '#rrggbb' + alpha -> 'rgba(r,g,b,a)'. */
function rgba(hex, a) { return 'rgba(' + parseInt(hex.slice(1, 3), 16) + ',' + parseInt(hex.slice(3, 5), 16) + ',' + parseInt(hex.slice(5, 7), 16) + ',' + a + ')'; }

/**
 * Cuts a ring (flat screen coordinates) at the near edge of the tilted view: keeps the part with y >= yCut (Sutherland-Hodgman),
 * so a big area that reaches past what is drawn is still filled up to that edge.
 */
function clipBelow(fx, fy, yCut) {
  const xs = [], ys = [], n = fx.length;
  if (!n) return { xs, ys };
  let px = fx[n - 1], py = fy[n - 1], pin = py >= yCut;
  for (let i = 0; i < n; i++) {
    const x = fx[i], y = fy[i], cin = y >= yCut;
    if (cin !== pin) { const t = (yCut - py) / (y - py); xs.push(px + (x - px) * t); ys.push(yCut); }
    if (cin) { xs.push(x); ys.push(y); }
    px = x; py = y; pin = cin;
  }
  return { xs, ys };
}

/**
 * The game's road pieces do not meet exactly: a road ends on its centre line while the junction piece after it starts on the lane, a few metres to the side. Drawn as is, the route steps sideways at every join. Both sides of a join are eased towards its middle over a short stretch (only points move, so indices into the line stay valid).
 */
function smoothJoins(pts, starts) {
  const o = Float32Array.from(pts), n = pts.length / 2;
  const seg = (p, q) => Math.hypot(o[q * 2] - o[p * 2], o[q * 2 + 1] - o[p * 2 + 1]);
  for (let i = 1; i < starts.length; i++) {
    const s = starts[i], e = s - 1, a0 = starts[i - 1], b1 = i + 1 < starts.length ? starts[i + 1] - 1 : n - 1;
    if (e < a0 || s > b1) continue;
    const gx = o[s * 2] - o[e * 2], gz = o[s * 2 + 1] - o[e * 2 + 1], g = Math.hypot(gx, gz);
    if (g < 0.3 || g > 25) continue; // joined already, or a real gap
    const len = Math.min(40, Math.max(8, g * 4));
    const ease = (from, to, step, sign) => {
      let total = 0;
      for (let k = from; k !== to; k += step) total += seg(k, k + step);
      const l = Math.max(0.01, Math.min(len, total / 2));
      for (let k = from, d = 0; ; k += step) {
        const t = 1 - d / l;
        if (t <= 0) break;
        pts[k * 2] += sign * gx / 2 * t; pts[k * 2 + 1] += sign * gz / 2 * t;
        if (k === to) break;
        d += seg(k, k + step);
      }
    };
    ease(e, a0, -1, 1);   // the end of the piece before moves half way towards the next
    ease(s, b1, 1, -1);   // the start of the next piece moves half way back
  }
  smoothLine(pts); smoothLine(pts);
}

/**
 * Inside junction pieces the route still hops from lane to lane in short sideways steps. Each point is replaced by the average of the line
 * around it (a triangle-weighted window along the line, up to 60 m each way; done twice). Where the road really bends the window shrinks, so a bend
 * is never cut by more than about half a metre; the ends of the line and real gaps stay where they are.
 */
function smoothLine(pts) {
  const n = pts.length / 2, o = Float32Array.from(pts), s = new Float64Array(n);
  for (let i = 1; i < n; i++) s[i] = s[i - 1] + Math.hypot(o[i * 2] - o[i * 2 - 2], o[i * 2 + 1] - o[i * 2 - 1]);
  for (let a = 0; a < n;) {
    let b = a;   // one run of the line without a gap
    while (b + 1 < n && s[b + 1] - s[b] <= 25) b++;
    const at = (t) => {   // the point at distance t along the run
      t = Math.max(s[a], Math.min(s[b], t));
      let lo = a, hi = b;
      while (hi - lo > 1) { const m = (lo + hi) >> 1; if (s[m] <= t) lo = m; else hi = m; }
      const f = s[hi] > s[lo] ? (t - s[lo]) / (s[hi] - s[lo]) : 0;
      return [o[lo * 2] + (o[hi * 2] - o[lo * 2]) * f, o[lo * 2 + 1] + (o[hi * 2 + 1] - o[lo * 2 + 1]) * f];
    };
    for (let i = a + 1; i < b; i++) {
      const t = s[i];
      // how sharply the road bends here: heading 15-60 m before against 15-60 m after
      const p0 = at(t - 60), p1 = at(t - 15), p2 = at(t + 15), p3 = at(t + 60);
      const h1 = Math.atan2(p1[1] - p0[1], p1[0] - p0[0]), h2 = Math.atan2(p3[1] - p2[1], p3[0] - p2[0]);
      let turn = Math.abs(h2 - h1); if (turn > Math.PI) turn = 2 * Math.PI - turn;
      const radius = 75 / Math.max(turn, 1e-3);
      const w = Math.min(60, Math.sqrt(12 * radius * 0.5), t - s[a], s[b] - t);   // a bend of radius r is cut by about w*w/(12r)
      if (w < 1) continue;
      let sx = 0, sz = 0, sw = 0;
      for (let k = -10; k <= 10; k++) {
        const q = at(t + w * k / 10), wt = 11 - Math.abs(k);
        sx += q[0] * wt; sz += q[1] * wt; sw += wt;
      }
      pts[i * 2] = sx / sw; pts[i * 2 + 1] = sz / sw;
    }
    a = b + 1;
  }
}

class MapView {
  constructor(canvas) {
    this.canvas = canvas;
    this.map = null;
    this.truckX = 0; this.truckZ = 0; this.bearing = 0; this.hasFix = false;
    this.flagOn = false; this.flagX = 0; this.flagZ = 0; // the finishing flag at the destination
    this.flagLink = false; // the flag stands beyond the end of the mapped roads (a drop-off spot in a yard): a dashed line joins them
    this.routePts = new Float32Array(0); this.routeEdgePt = new Int32Array(0); this.routeIdx = 0; this.routeLift = new Uint8Array(0); this.planLift = new Uint8Array(0);
    this.stops = []; // [{x,z}]
    this.marks = []; // signs on marked roads: [{x, z, kind}], kind 0 = not drivable in the game (red no-entry), 1 = avoided (amber '!')
    this.nextManeuver = null;
    this.onLongPress = null; this.onFreeChanged = null;
    this.userZoom = 1;
    this.free = false; this.freeCx = 0; this.freeCz = 0; this.freeBearing = 0;
    this.showPoiTypes = new Set([POI.FUEL, POI.PARKING]);
    this.widthsM = [7, 11, 18, 8];
    this.style = 'osm';   // the map style: a key of MAP_STYLES (an unknown one draws as 'osm')
    this.colors = []; this.casings = [];   // the style's road colours, set at every frame
    this.bufs = [[], [], [], []];
    this.tilt = 0; this.tiltMax = 52 * Math.PI / 180; this.speedKmh = 0; this.dragging = false;
    this.emptyText = 'Loading the map from your PC…'; // shown while there is no map (or the reason there is none)
    this.overview = false;   // showing the map without a car position (no game, no calibration): north up, free to pan
    this.bottomInset = 0;    // height of the page's bar over the bottom of the map (the attribution stays above it)
    // plan mode: the map shows a planned trip (north up, any zoom, no car) instead of following the car
    this.planMode = false; this.planPts = new Float32Array(0); this.planEdgePt = new Int32Array(0); this.pins = [];
    this.W = 0; this.H = 0;
    this.pointers = new Map();
    this.attach();
  }

  get viewBearing() { return this.free ? this.freeBearing : this.bearing; }
  pxPerM() { return this.userZoom * 0.55; }
  pivotX() { return this.W * 0.5; }
  pivotY() { return this.W > this.H ? this.H * 0.68 : this.H * 0.72; }

  resize() {
    const dpr = window.devicePixelRatio || 1;
    this.W = this.canvas.clientWidth; this.H = this.canvas.clientHeight;
    this.canvas.width = Math.round(this.W * dpr); this.canvas.height = Math.round(this.H * dpr);
    this.dpr = dpr;
  }

  minZoom() { return this.planMode ? 0.004 : 0.35; }
  zoomBy(f) { this.userZoom = Math.min(10, Math.max(this.minZoom(), this.userZoom * f)); }

  showPlan(cx, cz, zoom) {
    this.planMode = true; this.free = true; this.freeBearing = 0; this.freeCx = cx; this.freeCz = cz; this.userZoom = zoom;
  }
  hidePlan() {
    // without a car position the map stays where the plan was, north up (the overview); with one it follows the car again
    const overview = !this.hasFix;
    this.planMode = false; this.free = overview; this.overview = overview; this.freeBearing = 0; this.pins = []; this.planPts = new Float32Array(0); this.planEdgePt = new Int32Array(0); this.planLift = new Uint8Array(0); this.userZoom = 1;
  }

  enterFree() {
    const s = this.pxPerM(), ahead = -(this.H / 2 - this.pivotY()) / s;
    this.freeBearing = this.bearing;
    this.freeCx = this.truckX + ahead * Math.sin(this.bearing);
    this.freeCz = this.truckZ - ahead * Math.cos(this.bearing);
    this.free = true;
    if (this.onFreeChanged) this.onFreeChanged(true);
  }
  /** Shows the map north up around (cx, cz) while there is no car position; the view follows the car once it has one. */
  showOverview(cx, cz) {
    if (this.hasFix || this.planMode) return;
    this.overview = true; this.free = true; this.freeBearing = 0; this.freeCx = cx; this.freeCz = cz;
  }
  recentre() {
    if (!this.free || (this.overview && !this.hasFix)) return;
    this.overview = false;
    this.free = false;
    if (this.onFreeChanged) this.onFreeChanged(false);
  }

  toWorld(sx, sy) {
    if (!this.hasFix && !this.planMode && !this.free) return null;
    const s = this.pxPerM(), px = this.free ? this.W / 2 : this.pivotX(), py = this.free ? this.H / 2 : this.pivotY();
    const fl = this.unwarp(sx, sy, px, py, this.ecam(this.H, py));
    if (!fl) return null;
    const b = this.viewBearing, u = (fl[0] - px) / s, v = -(fl[1] - py) / s;
    const cx = this.free ? this.freeCx : this.truckX, cz = this.free ? this.freeCz : this.truckZ;
    return { x: cx + u * Math.cos(b) + v * Math.sin(b), z: cz + u * Math.sin(b) - v * Math.cos(b) };
  }

  // ----------------------------------------------------------------------- touch --
  attach() {
    const cv = this.canvas;
    let lp = null, moved = false, startX = 0, startY = 0, lastTap = 0, pinch0 = 0, zoom0 = 1;
    const dist = () => { const p = [...this.pointers.values()]; return Math.hypot(p[0].x - p[1].x, p[0].y - p[1].y); };
    cv.addEventListener('pointerdown', (e) => {
      cv.setPointerCapture(e.pointerId);
      this.pointers.set(e.pointerId, { x: e.offsetX, y: e.offsetY });
      if (this.pointers.size === 1) {
        moved = false; startX = e.offsetX; startY = e.offsetY;
        clearTimeout(lp);
        lp = setTimeout(() => {
          if (!moved && this.pointers.size === 1 && this.onLongPress) { const w = this.toWorld(startX, startY); if (w) this.onLongPress(w.x, w.z); moved = true; }
        }, 600);
      } else if (this.pointers.size === 2) { clearTimeout(lp); moved = true; pinch0 = dist(); zoom0 = this.userZoom; }
    });
    cv.addEventListener('pointermove', (e) => {
      const p = this.pointers.get(e.pointerId);
      if (!p) return;
      const dx = e.offsetX - p.x, dy = e.offsetY - p.y;
      p.x = e.offsetX; p.y = e.offsetY;
      if (this.pointers.size === 2) {
        if (pinch0 > 0) this.userZoom = Math.min(10, Math.max(this.minZoom(), zoom0 * dist() / pinch0));
        return;
      }
      if (!moved && Math.hypot(e.offsetX - startX, e.offsetY - startY) < 8) return;
      moved = true; clearTimeout(lp);
      if ((!this.hasFix && !this.planMode && !this.free) || !this.map) return;
      if (!this.free) this.enterFree();
      const s = this.pxPerM(), b = this.freeBearing, u = -dx / s, v = dy / s;
      this.freeCx += u * Math.cos(b) + v * Math.sin(b);
      this.freeCz += u * Math.sin(b) - v * Math.cos(b);
    });
    const up = (e) => {
      const had = this.pointers.has(e.pointerId);
      this.pointers.delete(e.pointerId);
      if (this.pointers.size === 0) {
        clearTimeout(lp);
        if (had && !moved) {
          const now = Date.now();
          if (!this.planMode && now - lastTap < 320) { this.userZoom = 1; lastTap = 0; } else lastTap = now;
        }
      }
    };
    cv.addEventListener('pointerup', up);
    cv.addEventListener('pointercancel', up);
    cv.addEventListener('contextmenu', (e) => e.preventDefault());
    cv.addEventListener('wheel', (e) => { e.preventDefault(); this.zoomBy(e.deltaY < 0 ? 1.15 : 1 / 1.15); }, { passive: false });
  }

  // --------------------------------------------------------------------- drawing --
  ecam(H, py) { return (py + 0.12 * H) * Math.tan(this.tiltMax); }

  // flat screen point -> tilted screen point and its depth scale
  warp(fx, fy, px, py, E) {
    if (this.tilt < 0.001) return [fx, fy, 1];
    const x0 = fx - px; let y0 = py - fy;
    const sT = Math.sin(this.tilt), cT = Math.cos(this.tilt), lim = -E / sT * 0.8;
    if (y0 < lim) y0 = lim;
    const sc = E / (E + y0 * sT);
    return [px + x0 * sc, py - y0 * cT * sc, sc];
  }

  unwarp(sx, sy, px, py, E) {
    if (this.tilt < 0.001) return [sx, sy];
    const sT = Math.sin(this.tilt), cT = Math.cos(this.tilt), yp = py - sy, den = E * cT - yp * sT;
    if (den <= 1e-6) return null;
    const y0 = yp * E / den, sc = E / (E + y0 * sT);
    return [px + (sx - px) / sc, py - y0];
  }

  draw() {
    const c = this.canvas.getContext('2d');
    const dpr = this.dpr || 1, W = this.W, H = this.H;
    c.setTransform(dpr, 0, 0, dpr, 0, 0);
    const m = this.map;
    // tilt: eases in while following the car, at any speed (the owner's choice), back to flat when looking around or planning
    const now = performance.now(), dt = Math.min(0.1, Math.max(0, (now - (this.lastT || now)) / 1000)); this.lastT = now;
    const target = !this.free && this.hasFix && m && !this.dragging && !this.planMode ? this.tiltMax : 0;
    this.tilt += Math.max(-dt * 1.6, Math.min(dt * 1.6, target - this.tilt));
    const tilted = this.tilt >= 0.001;
    const st = MAP_STYLES[this.style] || MAP_STYLES.osm;
    this.colors = [st.road0, st.road1, st.road2, st.road3]; this.casings = [st.casing0, st.casing1, st.casing2, st.casing3];
    c.fillStyle = st.bg; c.fillRect(0, 0, W, H);
    c.textAlign = 'center'; c.font = '16px sans-serif'; c.fillStyle = st.text;
    if (!m) { c.fillText(this.emptyText, W / 2, H / 2); return; }
    if (this.overview && this.hasFix) { this.overview = false; this.free = false; if (this.onFreeChanged) this.onFreeChanged(false); }   // the car has a position: follow it
    if (!this.hasFix && !this.planMode && !this.free) { c.fillText('Waiting for the car position…', W / 2, H / 2); return; }
    const s = this.pxPerM(), isFree = this.free, vb = this.viewBearing;
    const px = isFree ? W / 2 : this.pivotX(), py = isFree ? H / 2 : this.pivotY();
    const cs = Math.cos(vb), sn = Math.sin(vb);
    const cx = isFree ? this.freeCx : this.truckX, cz = isFree ? this.freeCz : this.truckZ;
    const E = this.ecam(H, py), yMax = 3.2 * H;
    const proj = (wx, wz) => { const a = wx - cx, b = wz - cz; return this.warp(px + (a * cs + b * sn) * s, py - (a * sn - b * cs) * s, px, py, E); };
    let radius = Math.hypot(Math.max(px, W - px), Math.max(py, H - py)) * 1.0 / s + 20;
    if (tilted) radius = Math.max(radius, yMax / s * 1.05 + 20);
    const zoomFactor = this.userZoom;
    const fs = (sc) => (tilted ? Math.min(1.1, Math.max(0.5, Math.pow(sc, 0.6))) : 1);
    const showLocal = zoomFactor > 0.3, showJunction = zoomFactor > 0.45;
    for (const b of this.bufs) b.length = 0;
    const drawRoads = !(this.planMode && zoomFactor < 0.06);   // zoomed far out while planning: just the route and the towns
    if (drawRoads) m.queryEdges(cx, cz, radius, (e) => {
      const cls = Math.min(3, m.eCls[e]);
      if ((cls === 0 && !showLocal) || (cls === 3 && !showJunction)) return;
      if (m.ePtStart[e + 1] - m.ePtStart[e] < 2) return;
      this.bufs[cls].push(e);
    });
    const BF = [1, 0.72, 0.55, 0.42, 0.3];
    const band = (sc) => (sc >= 0.8 ? 0 : sc >= 0.62 ? 1 : sc >= 0.48 ? 2 : sc >= 0.36 ? 3 : 4);

    // the OpenStreetMap background: one nonzero fill per area kind, in AREA_ORDER (holes are wound the other way, so they stay open)
    const flatX = (wx, wz) => px + ((wx - cx) * cs + (wz - cz) * sn) * s;
    const flatY = (wx, wz) => py - ((wx - cx) * sn - (wz - cz) * cs) * s;
    let yCut = -Infinity;   // tilted: rings are cut where the view's scale falls to 0.28 (the near edge of what is drawn)
    if (tilted) {
      let lo = py - 20 * H, hi = py;
      if (this.warp(px, lo, px, py, E)[2] >= 0.28) yCut = lo;
      else { for (let i = 0; i < 30; i++) { const mid = (lo + hi) / 2; if (this.warp(px, mid, px, py, E)[2] >= 0.28) hi = mid; else lo = mid; } yCut = hi; }
    }
    const byKind = [];
    for (const a of m.areas || []) {
      if (a.x1 < cx - radius || a.x0 > cx + radius || a.z1 < cz - radius || a.z0 > cz + radius) continue;
      if ((a.x1 - a.x0) * s < 2 && (a.z1 - a.z0) * s < 2) continue;   // under 2 px: skipped
      if (a.kind < 1 || a.kind > 9) continue;
      (byKind[a.kind] || (byKind[a.kind] = [])).push(a);
    }
    for (const k of AREA_ORDER) {
      if (!byKind[k]) continue;
      c.beginPath();
      let any = false;
      for (const a of byKind[k]) {
        for (let r = 0; r < a.xs.length; r++) {
          // flat screen points, leaving out those under 1 px from the last one kept (the level of detail: far fewer points zoomed out)
          const xs = a.xs[r], zs = a.zs[r], n = xs.length;
          let fx = [], fy = [], lx = 1e30, ly = 1e30;
          for (let i = 0; i < n; i++) {
            const dx = xs[i] - cx, dz = zs[i] - cz, x = px + (dx * cs + dz * sn) * s, y = py - (dx * sn - dz * cs) * s;
            if (Math.abs(x - lx) + Math.abs(y - ly) < 1) continue;
            fx.push(x); fy.push(y); lx = x; ly = y;
          }
          if (tilted) { const cut = clipBelow(fx, fy, yCut); fx = cut.xs; fy = cut.ys; }
          if (fx.length < 3) continue;
          if (!tilted) {
            c.moveTo(fx[0], fy[0]);
            for (let i = 1; i < fx.length; i++) c.lineTo(fx[i], fy[i]);
          } else {
            for (let i = 0; i < fx.length; i++) {
              const q = this.warp(fx[i], fy[i], px, py, E);
              if (i === 0) c.moveTo(q[0], q[1]); else c.lineTo(q[0], q[1]);
            }
          }
          any = true;   // no closePath: fill closes each ring itself, and closePath is slow on paths with many rings in Chrome
        }
      }
      if (any) { c.fillStyle = st[AREA_KEYS[k]]; c.fill('nonzero'); }
    }
    // rivers and streams (streams only from 0.25 px per metre)
    for (const w of m.waterways || []) {
      const river = w.kind === 1;
      if (!river && s < 0.25) continue;
      c.beginPath();
      let open = false, any = false;
      for (let i = 0; i < w.xs.length; i++) {
        const dx = w.xs[i] - cx, dz = w.zs[i] - cz, fx = flatX(w.xs[i], w.zs[i]), fy = flatY(w.xs[i], w.zs[i]);
        if (dx * dx + dz * dz > radius * radius || fy < yCut) { open = false; continue; }
        const q = this.warp(fx, fy, px, py, E);
        if (!open) { c.moveTo(q[0], q[1]); open = true; } else { c.lineTo(q[0], q[1]); any = true; }
      }
      if (!any) continue;
      c.strokeStyle = st.waterway; c.lineWidth = Math.max((river ? 6 : 2) * s, river ? 1.5 : 1); c.lineJoin = 'round'; c.lineCap = 'round';
      c.stroke();
    }

    // roads: outline pass, then fill pass; far roads (per depth band) are drawn thinner.
    // Roads on flyovers and bridges are drawn after the rest, raised and with a shadow, so the roads below pass underneath.
    const hasLift = !!(m.eHasLift && m.eHasLift.length);
    const elev = [[], [], [], []];
    if (hasLift) for (let cls = 0; cls < 4; cls++) { const keep = []; for (const e of this.bufs[cls]) (m.eHasLift[e] ? elev[cls] : keep).push(e); this.bufs[cls] = keep; }
    const liftK = tilted ? s * Math.sin(this.tilt) : 0;   // screen px for one metre of height
    const order = [3, 0, 1, 2];
    // mode 0: on the ground, 1: raised deck, 2: its shadow on the ground
    const buildPaths = (lists, mode) => {
      const paths = [[], [], [], []];
      for (const cls of order) {
        const set = paths[cls];
        const get = (bd) => set[bd] || (set[bd] = new Path2D());
        for (const e of lists[cls]) {
          const a = m.ePtStart[e], b = Math.min(m.ePtStart[e + 1], a + 255), n = b - a;
          const qs = [];
          for (let i = 0; i < n; i++) {
            const q = proj(m.ptX[a + i], m.ptZ[a + i]);
            if (mode) {
              const lf = 0.5 * m.ptLift[a + i];
              if (mode === 1) q[1] -= lf * liftK * q[2];
              else if (!tilted) { const o = Math.min(12, lf * s * 0.3); q[0] += o; q[1] += o; }
            }
            qs.push(q);
          }
          if (!tilted) {
            const p = get(0); p.moveTo(qs[0][0], qs[0][1]);
            for (let i = 1; i < n; i++) p.lineTo(qs[i][0], qs[i][1]);
            continue;
          }
          let cur = -1;
          for (let i = 0; i + 1 < n; i++) {
            const sc = (qs[i][2] + qs[i + 1][2]) / 2;
            if (sc < 0.28) { cur = -1; continue; }
            const bd = band(sc), p = get(bd);
            if (bd !== cur) { p.moveTo(qs[i][0], qs[i][1]); cur = bd; }
            p.lineTo(qs[i + 1][0], qs[i + 1][1]);
          }
        }
      }
      return paths;
    };
    c.lineCap = 'round'; c.lineJoin = 'round';
    const wid = (cls, bd) => Math.max(this.widthsM[cls] * s, cls === 2 ? 3.4 : 2.4) * BF[bd];
    const drawRoadSets = (lists, mode) => {
      if (mode === 2) {
        const sh = buildPaths(lists, 2);
        for (const cls of order) sh[cls].forEach((p, bd) => { if (p) { c.strokeStyle = 'rgba(6,8,14,0.41)'; c.lineWidth = wid(cls, bd) + 5; c.stroke(p); } });
        mode = 1;
      }
      const paths = buildPaths(lists, mode);
      for (const cls of order) paths[cls].forEach((p, bd) => { if (p) { c.strokeStyle = this.casings[cls]; c.lineWidth = wid(cls, bd) + 2.6; c.stroke(p); } });
      for (const cls of order) paths[cls].forEach((p, bd) => { if (p) { c.strokeStyle = this.colors[cls]; c.lineWidth = wid(cls, bd); c.stroke(p); } });
    };
    // the Nordschleife (and its pit lanes) under the roads: red with a white dash, as kerbs
    if (drawRoads) {
      c.lineCap = 'butt';
      for (let l = 0; l < m.racewayX.length; l++) {
        const xs = m.racewayX[l], zs = m.racewayZ[l], p = new Path2D();
        let open = false, any = false;
        for (let k = 0; k < xs.length; k++) {
          const near = Math.abs(xs[k] - cx) < radius * 1.5 && Math.abs(zs[k] - cz) < radius * 1.5;
          const q = proj(xs[k], zs[k]);
          if (!near || (tilted && q[2] < 0.28)) { open = false; continue; }
          if (!open) { p.moveTo(q[0], q[1]); open = true; } else { p.lineTo(q[0], q[1]); any = true; }
        }
        if (!any) continue;
        c.setLineDash([]); c.strokeStyle = 'rgb(200,30,36)'; c.lineWidth = 5; c.stroke(p);
        c.setLineDash([6, 6]); c.strokeStyle = '#fff'; c.stroke(p);
        c.setLineDash([]);
      }
      c.lineCap = 'round';
    }
    drawRoadSets(this.bufs, 0);

    // route
    const rp0 = this.planMode ? this.planPts : this.routePts, re0 = this.planMode ? this.planEdgePt : this.routeEdgePt;
    let rl = this.planMode ? this.planLift : this.routeLift;
    if (!rl || rl.length !== rp0.length / 2) rl = null;
    let rFirst = 0, rLast = 0, routeLifted = false;
    const rw = Math.max(10 * s, 6);
    if (rp0.length && re0.length) {
      const total = rp0.length / 2;
      rFirst = this.planMode ? 0 : re0[Math.min(Math.max(0, this.routeIdx - 1), re0.length - 1)];
      rLast = this.planMode ? total : Math.min(total, rFirst + 6000);
      if (rl) for (let p = rFirst; p < rLast && !routeLifted; p++) routeLifted = rl[p] > 0;
    }
    // deck false: the route on the ground; deck true: the parts on flyovers / bridges, raised; ghost: the ground route again, faint
    const drawRoute = (deck, ghost) => {
      if (rLast <= rFirst) return;
      const rp = [];
      let cur = -1, lq = null;
      for (let p = rFirst; p < rLast; p++) {
        const q = proj(rp0[p * 2], rp0[p * 2 + 1]);
        if (deck && rl) q[1] -= 0.5 * rl[p] * liftK * q[2];
        if (lq) {
          const segUp = !!rl && (rl[p] > 0 || rl[p - 1] > 0);
          const sc = (lq[2] + q[2]) / 2;
          if (segUp !== deck || sc < 0.28) cur = -1;
          else {
            const bd = tilted ? band(sc) : 0, path = rp[bd] || (rp[bd] = new Path2D());
            if (bd !== cur) { path.moveTo(lq[0], lq[1]); cur = bd; }
            path.lineTo(q[0], q[1]);
          }
        }
        lq = q;
      }
      if (!ghost) rp.forEach((p, bd) => { if (p) { c.strokeStyle = 'rgba(255,255,255,0.92)'; c.lineWidth = (rw + 5) * BF[bd]; c.stroke(p); } });
      rp.forEach((p, bd) => { if (p) { c.strokeStyle = ghost ? 'rgba(36,132,255,0.47)' : 'rgb(36,132,255)'; c.lineWidth = rw * BF[bd]; c.stroke(p); } });
    };
    drawRoute(false, false);
    if (hasLift) {
      drawRoadSets(elev, 2);
      if (routeLifted) { drawRoute(true, false); drawRoute(false, true); }   // the route below shows faintly through the deck above it
    }

    // scaled drawing around a point (labels keep facing the viewer, smaller in the distance)
    const at = (x, y, f, fn) => { if (Math.abs(f - 1) < 0.02) { fn(); return; } c.save(); c.translate(x, y); c.scale(f, f); c.translate(-x, -y); fn(); c.restore(); };
    const pill = (txt, sx, sy, fill, border, fg, size, pad) => {
      c.font = 'bold ' + size + 'px sans-serif'; c.textBaseline = 'middle'; c.textAlign = 'center';
      const w = c.measureText(txt).width + pad * 2, h = size + 6;
      c.beginPath(); if (c.roundRect) c.roundRect(sx - w / 2, sy - h / 2, w, h, 4); else c.rect(sx - w / 2, sy - h / 2, w, h);
      c.fillStyle = fill; c.fill();
      if (border) { c.strokeStyle = border; c.lineWidth = 1.6; c.stroke(); }
      c.fillStyle = fg; c.fillText(txt, sx, sy + 1); c.textBaseline = 'alphabetic';
    };
    // road-number shield, German style: Autobahn white on blue, Bundesstraße black on yellow, others black on white
    const shield = (txt, sx, sy) => {
      const autobahn = txt.startsWith('A '), bundes = txt.startsWith('B ');
      const fg = autobahn ? '#fff' : '#141414';
      pill(txt, sx, sy, autobahn ? 'rgb(0,64,176)' : bundes ? 'rgb(255,204,0)' : '#fff', fg, fg, 17, 6);
    };
    const visible = (q, mx, my) => !((tilted && q[2] < 0.3) || q[0] < -mx || q[0] > W + mx || q[1] < -my || q[1] > H + my);

    // finishing flag at the destination (the end of the mapped road can be well short of it)
    if (this.flagOn && !this.planMode) {
      const q = proj(this.flagX, this.flagZ), rp = this.routePts;
      if (this.flagLink && rp.length >= 2) {
        const r = proj(rp[rp.length - 2], rp[rp.length - 1]);
        if (!(tilted && (q[2] < 0.3 || r[2] < 0.3))) {
          c.save(); c.strokeStyle = 'rgba(255,255,255,0.9)'; c.lineWidth = 3; c.lineCap = 'round'; c.setLineDash([6, 4.5]);
          c.beginPath(); c.moveTo(r[0], r[1]); c.lineTo(q[0], q[1]); c.stroke(); c.restore();
        }
      }
      if (visible(q, 80, 80)) at(q[0], q[1], fs(q[2]), () => {
        c.fillStyle = 'rgba(0,0,0,0.35)'; c.beginPath(); c.ellipse(q[0], q[1] + 1, 7, 3, 0, 0, Math.PI * 2); c.fill();
        c.strokeStyle = '#fff'; c.lineWidth = 3.4; c.lineCap = 'round'; c.beginPath(); c.moveTo(q[0], q[1]); c.lineTo(q[0], q[1] - 50); c.stroke();
        const x0 = q[0] + 1.5, y0 = q[1] - 50, cell = 7;
        c.fillStyle = '#fff'; c.fillRect(x0, y0, cell * 5, cell * 4);
        c.fillStyle = '#000';
        for (let ix = 0; ix < 5; ix++) for (let iy = 0; iy < 4; iy++) if ((ix + iy) % 2 === 0) c.fillRect(x0 + ix * cell, y0 + iy * cell, cell, cell);
        c.strokeStyle = '#000'; c.lineWidth = 1.4; c.strokeRect(x0, y0, cell * 5, cell * 4);
      });
    }

    // big area (city) names
    if (true) { // area (city) names stay on at every zoom level
      const size = Math.min(34, Math.max(this.planMode ? 11 : 20, 26 * Math.pow(zoomFactor, 0.35)));
      c.textAlign = 'center'; c.textBaseline = 'middle';
      for (const ci of m.cities) {
        const dx = ci.x - cx, dz = ci.z - cz;
        if (dx * dx + dz * dz > radius * radius) continue;
        const q = proj(ci.x, ci.z);
        if (!visible(q, 120, 30)) continue;
        const name = ci.name.toUpperCase();
        at(q[0], q[1], fs(q[2]), () => {
          c.font = 'bold ' + size + 'px sans-serif';
          c.fillStyle = rgba(st.halo, 0.66); c.fillText(name, q[0] + 1.5, q[1] + 1.5);
          c.fillStyle = st.text; c.fillText(name, q[0], q[1]);
        });
      }
      c.textBaseline = 'alphabetic';
    }
    // road-number shields
    if (zoomFactor > 0.5) {
      for (const rl of m.roadLabels) {
        const dx = rl.x - cx, dz = rl.z - cz;
        if (dx > radius || dx < -radius || dz > radius || dz < -radius) continue;
        const q = proj(rl.x, rl.z);
        if (!visible(q, 40, 20)) continue;
        at(q[0], q[1], fs(q[2]), () => shield(rl.text, q[0], q[1]));
      }
    }
    // points of interest
    if (zoomFactor > 0.3) {
      const r = zoomFactor > 0.8 ? 24 : 18;
      for (const p of m.pois) {
        if (!this.showPoiTypes.has(p.type)) continue;
        const dx = p.x - cx, dz = p.z - cz;
        if (dx > radius || dx < -radius || dz > radius || dz < -radius) continue;
        const q = proj(p.x, p.z);
        if (!visible(q, r, r)) continue;
        at(q[0], q[1], fs(q[2]), () => {
          drawPoiIcon(c, p.type, q[0], q[1], r);
        });
      }
    }
    // planned trip: start, stops and destination pins
    if (this.planMode) {
      for (const pin of this.pins) {
        const q = proj(pin.x, pin.z);
        if (q[0] < -60 || q[0] > W + 60 || q[1] < -60 || q[1] > H + 60) continue;
        c.fillStyle = pin.color; c.beginPath(); c.arc(q[0], q[1], 20, 0, Math.PI * 2); c.fill();
        c.strokeStyle = '#fff'; c.lineWidth = 3; c.stroke();
        c.fillStyle = '#fff'; c.font = 'bold 22px sans-serif'; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText(pin.label, q[0], q[1] + 1); c.textBaseline = 'alphabetic';
      }
    }
    // signs on marked roads
    for (const mk of this.marks) {
      const q = proj(mk.x, mk.z);
      if (!visible(q, 40, 40)) continue;
      at(q[0], q[1], fs(q[2]), () => {
        const r = 14;
        c.fillStyle = mk.kind === 0 ? 'rgb(211,47,47)' : 'rgb(255,160,0)'; c.beginPath(); c.arc(q[0], q[1], r, 0, Math.PI * 2); c.fill();
        c.strokeStyle = '#fff'; c.lineWidth = 3; c.stroke();
        if (mk.kind === 0) { c.fillStyle = '#fff'; c.fillRect(q[0] - 9, q[1] - 2.5, 18, 5); }
        else { c.fillStyle = '#000'; c.font = 'bold 18px sans-serif'; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText('!', q[0], q[1] + 1); c.textBaseline = 'alphabetic'; }
      });
    }
    // waypoints
    (this.planMode ? [] : this.stops).forEach((sp, i) => {
      const q = proj(sp.x, sp.z);
      if (q[0] < -60 || q[0] > W + 60 || q[1] < -60 || q[1] > H + 60) return;
      at(q[0], q[1], fs(q[2]), () => {
        c.fillStyle = 'rgb(25,118,210)'; c.beginPath(); c.arc(q[0], q[1], 17, 0, Math.PI * 2); c.fill();
        c.strokeStyle = 'rgb(18,92,58)'; c.lineWidth = 3; c.stroke();
        c.fillStyle = '#fff'; c.font = 'bold 20px sans-serif'; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText(String(i + 1), q[0], q[1] + 1); c.textBaseline = 'alphabetic';
      });
    });
    // next maneuver marker
    const nm = this.planMode ? null : this.nextManeuver;
    if (nm) {
      const q = proj(nm.x, nm.z);
      if (q[0] > -80 && q[0] < W + 80 && q[1] > -80 && q[1] < H + 80) {
        at(q[0], q[1], fs(q[2]), () => {
          const r = 26;
          c.fillStyle = '#fff'; c.beginPath(); c.arc(q[0], q[1], r, 0, Math.PI * 2); c.fill();
          c.strokeStyle = 'rgb(18,92,58)'; c.lineWidth = 3; c.stroke();
          if (!isFree) Glyphs.draw(c, nm.turn, nm.exitNo, nm.angleDeg, q[0], q[1], r * 1.55, 'rgb(18,92,58)');
          else { c.fillStyle = 'rgb(18,92,58)'; c.beginPath(); c.arc(q[0], q[1], r * 0.35, 0, Math.PI * 2); c.fill(); }
        });
      }
    }
    // haze over the far distance
    if (tilted) {
      const sT = Math.sin(this.tilt), cT = Math.cos(this.tilt);
      const yFar = py - yMax * cT * (E / (E + yMax * sT)), fadeTo = Math.max(yFar + 60, H * 0.2);
      const g = c.createLinearGradient(0, 0, 0, fadeTo), a = Math.min(1, this.tilt / this.tiltMax);
      g.addColorStop(0, st.bg); g.addColorStop(0.35, rgba(st.bg, a)); g.addColorStop(1, rgba(st.bg, 0));
      c.fillStyle = g; c.fillRect(0, 0, W, fadeTo);
    }
    // OpenStreetMap licence: the attribution stays visible on every map view
    c.font = '11px sans-serif'; c.textAlign = 'right'; c.textBaseline = 'alphabetic';
    const attr = '© OpenStreetMap contributors', aw = c.measureText(attr).width, ay = H - this.bottomInset - 4;
    c.fillStyle = rgba(st.halo, 0.6); c.fillRect(W - aw - 10, ay - 15, aw + 10, 19);
    c.fillStyle = st.text; c.fillText(attr, W - 5, ay);
    c.textAlign = 'center';
    // car (flat at the pivot)
    if (this.planMode || !this.hasFix) return;   // no car position: no car marker
    const t = 15;
    c.save(); c.translate(px, py); c.rotate(this.bearing - vb);
    c.beginPath(); c.moveTo(0, -t * 1.2); c.lineTo(t * 0.85, t * 0.85); c.lineTo(0, t * 0.4); c.lineTo(-t * 0.85, t * 0.85); c.closePath();
    c.fillStyle = 'rgb(0,214,120)'; c.fill(); c.strokeStyle = '#fff'; c.lineWidth = 2.5; c.stroke();
    c.restore();
  }
}
