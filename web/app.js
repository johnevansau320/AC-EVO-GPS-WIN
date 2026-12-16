'use strict';
/* AC EVO GPS web app: UI and glue. Served by the Windows app at http://<pc>:31388/ */

const $ = (id) => document.getElementById(id);
// Settings and trips live in localStorage under "acevogps."; where storage is refused (private browsing) they last for the session only.
// Every value is also kept in memory (as JSON, so each get is a fresh copy, as from storage).
const lsMemory = new Map();
const ls = {
  get(k, d) {
    try {
      const v = lsMemory.has(k) ? lsMemory.get(k) : localStorage.getItem('acevogps.' + k);
      return v === null || v === undefined ? d : JSON.parse(v);
    } catch (e) { return d; }
  },
  set(k, v) {
    const json = JSON.stringify(v);
    lsMemory.set(k, json);
    try { localStorage.setItem('acevogps.' + k, json); } catch (e) { /* private mode: kept for this session */ }
  },
};
const fmt = (v, d = 0) => Number(v).toLocaleString('en-US', { minimumFractionDigits: d, maximumFractionDigits: d });

// ---------------------------------------------------------------------------- state --
let map = null, router = null, nav = null, car = null, search = null, raceway = null;
const gate = new GuidanceGate();
const motion = new MotionFilter();
let routeMode = ROUTE_MODES.find((m) => m.key === ls.get('mode', 'FASTEST')) || ROUTE_MODES[0];
let hasDest = false, destX = 0, destZ = 0, destName = '', destIsPoi = false;
let offAnnounced = false;
let resume = null; // {x,z,name,stops} while a POI detour is active
let waypoints = [];
let afterM = 0, afterS = 0, startLabel = 'Start';
let avoidPoints = ls.get('avoid', []);
// roads the user marked as not drivable in the game: the camelCase shape of the Windows app's NotDrivable.Entry, so the lists can be merged
let notDrivable = (() => { const l = ls.get('notDrivable', []); return Array.isArray(l) ? l.filter((e) => e && Number.isFinite(e.wayId)) : []; })();
// the PC's trip and marked roads (/api/shared): its trip is mirrored here, its marked roads are avoided and signed as well as this app's own
let sharedRev = null, mirrored = null, sharedNotDrivable = [], sharedAvoid = [];
let routeRemainingM = -1, routeEtaS = -1, paceRatio = 1, lastPaceMs = 0, lastNextText = '';
let pendingReroute = false;   // a reroute that could not run (no driving position, or a map reload): done once guidance runs again
let routing = false, lastReroute = 0, place = '', lastPlaceCheck = 0;
let driveBase = 0, driveMs = 0, driveMaxKmh = 0, lastDriveMs = 0;
let tripOpen = false, statusMsg = '';

const mapView = new MapView($('map'));
// Settings > Map style: 'osm' (OpenStreetMap, light; the default) or 'dark'
mapView.style = ls.get('map_style', 'osm') === 'dark' ? 'dark' : 'osm';
function setMapStyle(st) { st = st === 'dark' ? 'dark' : 'osm'; ls.set('map_style', st); mapView.style = st; }
const telemetry = new TelemetryClient(onCar, (t) => { statusMsg = t; $('status').textContent = t; });

// ------------------------------------------------------------------------------ voice --
const voice = {
  enabled: ls.get('voice', true), output: ls.get('voice_out', 0), unlocked: false, pcWarned: false,
  unlock() {
    if (this.unlocked || !('speechSynthesis' in window)) return;
    this.unlocked = true;
    try { const u = new SpeechSynthesisUtterance(' '); u.volume = 0; speechSynthesis.speak(u); } catch (e) { /* ignore */ }
  },
  say(text) {
    if (!this.enabled || !text) return;
    if (this.output !== 0) {
      fetch('/say', { method: 'POST', body: text }).then((r) => { if (!r.ok) throw new Error(); }).catch(() => {
        if (!this.pcWarned) { this.pcWarned = true; toast('PC speaker unreachable - using this device'); }
        if (this.output === 1) this.speakLocal(text);
      });
    }
    if (this.output !== 1) this.speakLocal(text);
  },
  speakLocal(text) {
    if (!('speechSynthesis' in window)) return;
    try {
      speechSynthesis.cancel();
      const u = new SpeechSynthesisUtterance(text);
      u.lang = navigator.language || 'en-US'; u.rate = 1.0;
      speechSynthesis.speak(u);
    } catch (e) { /* ignore */ }
  },
};
document.addEventListener('pointerdown', () => voice.unlock(), { once: true });

// ------------------------------------------------------------------------------- UI helpers --
let toastTimer = 0;
function toast(t) {
  const el = $('toast'); el.textContent = t; el.style.display = 'block';
  clearTimeout(toastTimer); toastTimer = setTimeout(() => { el.style.display = 'none'; }, 3500);
}

/** Modal dialog: opts {title, message, items:[text], onItem(i), input:{value,placeholder}, buttons:[{label,fn,primary}], build(bodyEl)} */
function modal(opts) {
  const bg = $('modalBg'), box = $('modal');
  box.innerHTML = '';
  const close = () => { bg.style.display = 'none'; box.innerHTML = ''; };
  const h = document.createElement('h2'); h.textContent = opts.title || ''; box.appendChild(h);
  const body = document.createElement('div'); body.className = 'body'; box.appendChild(body);
  if (opts.message) { const p = document.createElement('div'); p.textContent = opts.message; body.appendChild(p); }
  let input = null;
  if (opts.input) {
    input = document.createElement('input'); input.type = opts.input.type || 'text';
    input.value = opts.input.value || ''; input.placeholder = opts.input.placeholder || '';
    input.autocomplete = 'off'; input.autocapitalize = 'off'; input.spellcheck = false;
    body.appendChild(input);
  }
  let list = null;
  const renderItems = (items) => {
    if (!list) { list = document.createElement('div'); list.className = 'list'; body.appendChild(list); }
    list.innerHTML = '';
    items.forEach((t, i) => {
      const d = document.createElement('div'); d.textContent = t;
      d.addEventListener('click', () => { close(); opts.onItem(i); });
      list.appendChild(d);
    });
  };
  if (opts.items) renderItems(opts.items);
  if (opts.build) opts.build(body, close);
  const acts = document.createElement('div'); acts.className = 'acts'; box.appendChild(acts);
  const buttons = opts.buttons || [{ label: 'Close' }];
  for (const b of buttons) {
    const bt = document.createElement('button'); bt.textContent = b.label; if (b.primary) bt.className = 'primary';
    bt.addEventListener('click', () => { const keep = b.fn ? b.fn(input ? input.value : null) : null; if (keep !== 'keep') close(); });
    acts.appendChild(bt);
  }
  bg.style.display = 'flex';
  bg.onclick = (e) => { if (e.target === bg) close(); };
  if (input) setTimeout(() => { input.focus(); if (input.type === 'text') input.select(); }, 50);
  return { close, input, renderItems };
}

function formatDuration(min) {
  const m = Math.round(min);
  if (m >= 60) return Math.floor(m / 60) + 'h ' + String(m % 60).padStart(2, '0') + 'm';
  return m + 'm';
}
function clockAfter(sec) {
  const d = new Date(Date.now() + sec * 1000);
  return String(d.getHours()).padStart(2, '0') + ':' + String(d.getMinutes()).padStart(2, '0');
}

// ------------------------------------------------------------------------------ layout --
function layout() {
  mapView.resize();
  const h = window.innerHeight, barBottom = 6 + 96 + 6;
  const zoomTop = h / 2 - 56;
  const top = Math.max(barBottom, (barBottom + zoomTop) / 2 - 50);
  $('compass').style.top = top + 'px';
}
window.addEventListener('resize', layout);
window.addEventListener('orientationchange', () => setTimeout(layout, 200));

// ---------------------------------------------------------------------------------- map --
let mapVersion = null;   // the version (from /info) of the map in use

/** The map version the Windows app serves now, or null when it cannot be read. */
async function servedMapVersion() {
  try { const r = await fetch('/info', { cache: 'no-store' }); if (!r.ok) return null; const j = await r.json(); return j && typeof j.mapVersion === 'string' ? j.mapVersion : null; } catch (e) { return null; }
}

/** The Windows app installed another map: load it, and take a route on to the same place on the new map. */
async function checkMapVersion() {
  if (!map || mapVersion === null) return;
  const v = await servedMapVersion();
  if (v === null || v === mapVersion) return;
  if (!(await loadMap(true))) return;
  if (hasDest) computeRoute(destX, destZ, destName, { reroute: true });
  toast('Map updated to ' + v);
}

/** Downloads and reads /map.bin; quiet (a map update) keeps the old map and route on screen while it loads. Returns true when loaded. */
async function loadMap(quiet = false) {
  if (!quiet) setBannerMessage('Downloading the map from your PC…');
  try {
    const version = await servedMapVersion();
    if (typeof DecompressionStream === 'undefined') throw new Error('This browser cannot read the map. It needs Safari / iPadOS 16.4 or later, or a current Chrome, Edge or Firefox.');
    const r = await fetch('/map.bin', { cache: 'no-cache' });
    if (r.status === 404) throw new Error('No map is installed in AC EVO GPS on the PC yet');
    if (!r.ok) throw new Error('HTTP ' + r.status);
    const total = parseInt(r.headers.get('Content-Length') || '0', 10);
    const reader = r.body.getReader(), chunks = [];
    let got = 0;
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      chunks.push(value); got += value.length;
      if (total && !quiet) setBannerMessage('Downloading the map… ' + Math.round(got * 100 / total) + '%');
    }
    if (!quiet) setBannerMessage('Unpacking the map…');
    await new Promise((res) => setTimeout(res, 30));
    const m = await MapData.load(await new Blob(chunks).arrayBuffer());
    if (!quiet) setBannerMessage('Building the road network…');
    await new Promise((res) => setTimeout(res, 30));
    if (quiet && nav) nav.clear();   // the old route's edges mean nothing on the new map
    useMap(m);
    mapVersion = version;
    if (!quiet) { setBannerMessage(null); toast('Map loaded: ' + m.cities.length + ' places, ' + fmt(m.edgeCount) + ' road segments'); }
    return true;
  } catch (e) {
    if (quiet) return false;   // a failed update keeps the map in use; the next check tries again
    mapView.emptyText = 'No map';
    setBannerMessage('Could not load the map: ' + (e.message || e));
    if (!map) setTimeout(() => { if (!map) loadMap(); }, 10000);   // no map yet (none installed, or the PC restarted): try again
    return false;
  }
}
setInterval(checkMapVersion, 60000);   // the Windows app may install a newer map while the page is open

/** Puts a loaded map to work: router (with the route mode, avoided and not drivable roads), navigator, search and map view. */
function useMap(m) {
  const rt = new Router(m);
  rt.mode = routeMode;
  map = m; router = rt; applyBlocks(); nav = new Navigator(m, rt); search = new PlaceSearch(m); raceway = new RacewayDetector(m, rt);
  if (hasDest) pendingReroute = true;   // the old route's edges mean nothing on this map: route again to the same place
  mapView.map = m;
  const ns = m.nordschleife;   // until the car has a position, show the map around the Nürburgring
  mapView.showOverview(ns ? ns.x : 0, ns ? ns.z : 0);
}

// ------------------------------------------------------------------------------ banner --
let bannerMsg = null, lastManeuverKey = '';
function setBannerMessage(t) {
  bannerMsg = t;
  $('bMsg').style.display = t ? 'block' : 'none'; $('bMsg').textContent = t || '';
  $('bMain').style.display = t ? 'none' : 'block';
  if (t) { clearGlyph($('bGlyph')); $('bThen').style.display = 'none'; }
}
function clearGlyph(cv) { const c = cv.getContext('2d'); c.clearRect(0, 0, cv.width, cv.height); }
function drawGlyphOn(cv, turn, exitNo, angle, size) {
  const dpr = window.devicePixelRatio || 1;
  if (cv.width !== size * dpr) { cv.width = size * dpr; cv.height = size * dpr; cv.style.width = size + 'px'; cv.style.height = size + 'px'; }
  const c = cv.getContext('2d'); c.setTransform(dpr, 0, 0, dpr, 0, 0); c.clearRect(0, 0, size, size);
  Glyphs.draw(c, turn, exitNo, angle, size / 2, size / 2, size, '#fff');
}
function setManeuver(next, dist, what, then) {
  if (bannerMsg) setBannerMessage(null);
  $('bDist').textContent = dist; $('bWhat').textContent = what;
  const key = next.turn + next.exitNo + Math.round(next.angleDeg);
  if (key !== lastManeuverKey) { lastManeuverKey = key; drawGlyphOn($('bGlyph'), next.turn, next.exitNo, next.angleDeg, 76); }
  const t = then && then.turn !== Turn.ARRIVE ? then : null;
  $('bThen').style.display = t ? 'block' : 'none';
  if (t) { const c = $('bThenGlyph').getContext('2d'); c.clearRect(0, 0, 64, 64); Glyphs.draw(c, t.turn, t.exitNo, t.angleDeg, 32, 32, 58, '#fff'); }
}
function clearManeuver() { lastManeuverKey = ''; $('bDist').textContent = ''; $('bWhat').textContent = 'No route - tap Search or Nordschleife'; clearGlyph($('bGlyph')); $('bThen').style.display = 'none'; }

function setLanes(lanes, caption) {
  const cv = $('lanes');
  if (!lanes || tripOpen) { cv.style.display = 'none'; return; }
  cv.style.display = 'block';
  LanePanel.draw(cv, lanes, caption || '');
}

// --------------------------------------------------------------------------- telemetry --
// as the Windows app's OnCar: the motion filter follows the car only while driving; without a position there is no car marker
function onCar(s) {
  car = s;
  const now = performance.now();
  const driving = s.status === 'driving' && s.hasPosition;
  // the first position counts even while paused (the page opened with the game paused): after that only driving moves it
  if (driving || (s.hasPosition && !motion.haveFix)) motion.update(s, now);
  const hadFix = mapView.hasFix;
  mapView.hasFix = s.hasPosition && motion.haveFix;
  if (hadFix && !s.hasPosition && map) mapView.showOverview(motion.x, motion.z);   // the game stopped: keep showing the map there
  mapView.speedKmh = s.speedKmh;
  const gs = gate.update(s.status, driving && !!raceway && raceway.onRaceway(motion.x, motion.z), now);
  statusMsg = gs === 'onRaceway' ? 'On the Nordschleife' : statusText(s.status, place);
  $('status').textContent = statusMsg;
  $('speed').textContent = Math.round(Math.max(0, Units.speed(s.speedKmh)));
  if (driving && router && router.speedLimitAt) s.speedLimitKmh = router.speedLimitAt(motion.x, motion.z, motion.bearing);
  const lim = $('limit');
  if (s.speedLimitKmh > 0) { lim.textContent = Math.round(Units.speed(s.speedLimitKmh)); lim.style.visibility = 'visible'; } else lim.style.visibility = 'hidden';
  trackDrive(s, now);
  if (tripOpen) updateTrip();
  if (driving) updatePlace(now);
  if (gs === 'guide' && hasCarPosition() && pendingReroute && hasDest && !routing) computeRoute(destX, destZ, destName, { reroute: true });
  if (gs === 'guide' && hasCarPosition()) navTick();   // held: the route stays as it is, nothing is said and nothing counts as off route
}
const hasCarPosition = () => !!(car && car.hasPosition && motion.haveFix);

// ------------------------------------------------------------------------- navigation --
function navTick() {
  const n = nav;
  if (!n || !n.active) return;
  const st = n.update(motion.x, motion.z, motion.speedMps);
  mapView.routeIdx = n.currentIndex; mapView.nextManeuver = st.next;
  if (st.speech) voice.say(st.speech);
  if (st.arrived && waypoints.length) {
    const wp = waypoints.shift();
    n.clear(); syncStops();
    voice.say('Waypoint reached. Continuing to ' + (waypoints.length ? waypoints[0].name : destName));
    toast('Waypoint reached: ' + wp.name);
    computeRoute(destX, destZ, destName, { reroute: true });
    return;
  }
  if (st.arrived && resume) {
    const r = resume; resume = null; n.clear();
    voice.say('Back on route to ' + r.name);
    waypoints = r.stops.slice(); syncStops();
    computeRoute(r.x, r.z, r.name, { keepStops: true });
    return;
  }
  if (st.arrived) {
    mapView.flagOn = false;
    $('info').textContent = 'Arrived at ' + destName;
    setBannerMessage('You have arrived'); clearManeuver();
    n.clear(); mapView.routePts = new Float32Array(0); mapView.routeEdgePt = new Int32Array(0); mapView.nextManeuver = null;
    hasDest = false; setLanes(null);
    return;
  }
  const next = st.next;
  lastNextText = next ? n.instruction(next) + (next.onto ? ' onto ' + next.onto : '') + ' in ' + n.shortDistance(st.distToNextM) + (next.towards ? ' towards ' + next.towards : '') : '';
  const totM = st.remainingM + afterM, totS = st.remainingS + afterS;
  routeRemainingM = totM;
  if (next) {
    const what = n.instruction(next); setManeuver(next, n.shortDistance(st.distToNextM), what.charAt(0).toUpperCase() + what.slice(1) + (next.onto ? ' onto ' + next.onto : '') + (next.towards ? ' towards ' + next.towards : ''), st.following);
  }
  if (!tripOpen && st.lanes && st.lanesDistM < 2500) setLanes(st.lanes, n.shortDistance(st.lanesDistM)); else setLanes(null);
  updatePace(n);
  routeEtaS = totS / paceRatio;
  const label = waypoints.length ? destName + ' (via ' + waypoints.length + ' stop' + (waypoints.length > 1 ? 's' : '') + ', next: ' + waypoints[0].name + ')' : destName;
  $('info').textContent = label + '\n' + n.shortDistance(totM) + ' · ' + formatDuration(routeEtaS / 60) + ' · Arrive ' + clockAfter(routeEtaS);
  if (st.onRoute) offAnnounced = false; // said again only after the car has really been back on a route
  if (st.offRoute) rerouteIfNeeded();
}

/** Learns how fast the car really travels compared with the router's speeds, so the ETA follows reality. */
function updatePace(n) {
  const now = performance.now(), dt = (now - lastPaceMs) / 1000;
  lastPaceMs = now;
  const model = n.modelSpeedMps, actual = motion.speedMps;
  if (dt <= 0 || dt > 5 || model < 5 || actual < 3) return;
  const ratio = Math.min(1.3, Math.max(0.35, actual / model));
  const a = 1 - Math.exp(-dt / 90);
  paceRatio = Math.min(1.2, Math.max(0.4, paceRatio + (ratio - paceRatio) * a));
}

function rerouteIfNeeded() {
  const now = performance.now();
  if (!hasDest || routing || now - lastReroute < 4000) return;
  if (Math.hypot(motion.x - destX, motion.z - destZ) < 120) return;
  // only recalculate once the car is back on a mapped road
  if (router && !router.snap(motion.x, motion.z, motion.bearing, 35)) return;
  lastReroute = now;
  if (!offAnnounced) { offAnnounced = true; voice.say('Recalculating'); } // once per time off the route, not every few seconds
  computeRoute(destX, destZ, destName, { reroute: true });
}
function rerouteForModeChange() { if (hasDest && nav && nav.active && !routing) computeRoute(destX, destZ, destName, { reroute: true }); }

function cancelRoute() {
  mirrored = null; resume = null; destIsPoi = false; mapView.flagOn = false; waypoints = []; afterM = 0; afterS = 0; syncStops();
  if (nav) nav.clear();
  routeEtaS = -1; routeRemainingM = -1; lastNextText = ''; paceRatio = 1; hasDest = false;
  mapView.routePts = new Float32Array(0); mapView.routeEdgePt = new Int32Array(0); mapView.nextManeuver = null;
  setBannerMessage(null); clearManeuver(); setLanes(null);
  $('info').textContent = 'No route';
}

/** opts: announce, isPoi, reroute, keepStops */
function computeRoute(x, z, name, opts = {}) {
  const r = router, n = nav, m = map;
  if (!r || !n || !m) { toast('Map not loaded yet'); return; }
  if (!hasCarPosition()) {
    if (opts.reroute) pendingReroute = true;   // said nothing: it is done when the car has a position again
    else toast(noPositionText(car && car.status));
    return;
  }
  if (routing) { if (opts.reroute) pendingReroute = true; return; }
  routing = true;
  if (opts.reroute) pendingReroute = false;
  if (!opts.reroute) {
    mirrored = null;   // a trip started here is this app's own (a PC trip being mirrored sets it again after this)
    if (opts.isPoi) {
      if (hasDest && !destIsPoi) resume = { x: destX, z: destZ, name: destName, stops: waypoints.slice() };
      waypoints = [];
    } else { resume = null; if (!opts.keepStops) waypoints = []; }
    destIsPoi = !!opts.isPoi;
  }
  destX = x; destZ = z; destName = name; hasDest = true;
  if (!opts.reroute && !opts.isPoi && !opts.keepStops) startLabel = place.replace(/^Near /, '') || 'Start';
  syncStops();
  const leg = waypoints[0] || null;
  const tx = leg ? leg.x : x, tz = leg ? leg.z : z, tname = leg ? leg.name : name;
  const chain = waypoints.slice(1).map((w) => ({ x: w.x, z: w.z })).concat([{ x, z }]);
  const legIsStop = !!leg;
  const sx = motion.x, sz = motion.z, brg = motion.bearing;
  if (opts.announce) setBannerMessage('Calculating route to ' + tname + '…');
  setTimeout(() => { // let the "calculating" message paint first
    try {
      const snap = r.snap(sx, sz, brg, 60) || r.snap(sx, sz, null, 200);
      if (!snap) { setBannerMessage('You are not on a known road'); return; }
      const node = r.nearestMainNode(tx, tz);
      if (node < 0) { setBannerMessage('Destination is not reachable by road'); return; }
      const remaining = Math.max(1, m.eLen[snap.de >> 1] - snap.along);
      const res = r.route(snap.de, remaining, node);
      if (!res) { setBannerMessage('No route found'); return; }
      let am = 0, asec = 0, prev = node;
      if (legIsStop) for (const c of chain) {
        const nn = r.nearestMainNode(c.x, c.z);
        if (nn < 0 || nn === prev || r.outCount(prev) === 0) continue;
        const ide = r.outAt(prev, 0), rr = r.route(ide, m.eLen[ide >> 1], nn);
        if (rr) { am += rr.lengthM; asec += rr.timeS; }
        prev = nn;
      }
      let total = 0;
      for (const de of res.edges) total += m.deCount(de);
      const pts = new Float32Array(total * 2), lift = new Uint8Array(total), starts = new Int32Array(res.edges.length);
      let p = 0;
      res.edges.forEach((de, i) => { starts[i] = p; for (let k = 0; k < m.deCount(de); k++) { pts[p * 2] = m.deX(de, k); pts[p * 2 + 1] = m.deZ(de, k); lift[p] = Math.round(m.deLift(de, k) * 2); p++; } });
      smoothJoins(pts, starts);
      n.arriveWord = legIsStop ? 'your waypoint' : 'your destination';
      mapView.flagOn = true; mapView.flagLink = false; mapView.flagX = x; mapView.flagZ = z;
      afterM = am; afterS = asec;
      n.setRoute(res, remaining, !!opts.reroute);
      mapView.routePts = pts; mapView.routeLift = lift; mapView.routeEdgePt = starts; mapView.routeIdx = 0;
      setBannerMessage(null);
      if (opts.announce) voice.say(legIsStop
        ? 'Route to ' + tname + ', the first of ' + (waypoints.length + 1) + ' stops. ' + n.spokenDistance(res.lengthM) + '. ' + routeMode.label + ' routing.'
        : 'Route to ' + name + '. ' + n.spokenDistance(res.lengthM) + '. ' + routeMode.label + ' routing.');
      navTick();
    } catch (e) {
      setBannerMessage('Routing failed: ' + (e.message || e));
    } finally { routing = false; }
  }, 30);
}

// ------------------------------------------------------------------------------ waypoints --
function syncStops() { mapView.stops = waypoints.map((w) => ({ x: w.x, z: w.z })); }
function addWaypoint(x, z, name) {
  if (!hasDest) { toast('Create a route first, then add waypoints'); return; }
  if (routing) { toast('Still planning - try again in a moment'); return; }
  waypoints.push({ x, z, name }); syncStops();
  toast('Waypoint ' + waypoints.length + ' added: ' + name);
  voice.say('Waypoint added: ' + name);
  rerouteForModeChange();
}
function showStops() {
  if (!hasDest) { toast('Create a route with Search first, then add waypoints here'); return; }
  const names = waypoints.map((w, i) => (i + 1) + '. ' + w.name).concat('Destination: ' + destName);
  modal({
    title: 'Route stops', items: names, onItem: (i) => { if (i < waypoints.length) stopOptions(i); },
    buttons: [{ label: 'Close' }, { label: 'Clear waypoints', fn: () => { waypoints = []; syncStops(); rerouteForModeChange(); } },
      { label: 'Add waypoint', primary: true, fn: () => { setTimeout(() => showSearch(true), 0); } }],
  });
}
function stopOptions(i) {
  const w = waypoints[i]; if (!w) return;
  modal({
    title: w.name, items: ['Remove', 'Move earlier', 'Move later'],
    onItem: (k) => {
      if (k === 0) waypoints.splice(i, 1);
      else if (k === 1 && i > 0) { waypoints.splice(i, 1); waypoints.splice(i - 1, 0, w); }
      else if (k === 2 && i < waypoints.length - 1) { waypoints.splice(i, 1); waypoints.splice(i + 1, 0, w); }
      syncStops(); rerouteForModeChange();
    },
    buttons: [{ label: 'Cancel' }],
  });
}

// --------------------------------------------------------------------------- saved trips --
const loadTrips = () => ls.get('trips', []);
function saveCurrentTrip() {
  if (!hasDest || !nav || !nav.active) { toast('Plan a route first, then save it'); return; }
  if (destIsPoi) { toast('Finish the POI detour first, then save the trip'); return; }
  const def = startLabel + ' → ' + destName;
  modal({
    title: 'Save this trip as', input: { value: def },
    buttons: [{ label: 'Cancel' }, { label: 'Save', primary: true, fn: (v) => {
      const name = (v || '').trim() || def;
      const list = loadTrips().filter((t) => t.name !== name);
      list.unshift({ name, mode: routeMode.key, dest: { x: destX, z: destZ, name: destName }, stops: waypoints.map((w) => ({ ...w })), len: Math.max(0, routeRemainingM) });
      ls.set('trips', list); toast('Trip saved: ' + name);
    } }],
  });
}
function showTrips() {
  const list = loadTrips();
  const rows = list.map((t) => {
    const md = (ROUTE_MODES.find((m) => m.key === t.mode) || {}).label || '';
    return t.name + '\n' + (t.len >= 100 ? Units.short(t.len) + ' · ' : '') + t.stops.length + ' waypoint' + (t.stops.length === 1 ? '' : 's') + ' · ' + md;
  });
  modal({
    title: 'Saved trips', message: list.length ? '' : 'No saved trips yet. Use Plan a trip (no game needed), or plan a route while driving and tap Save current trip.',
    items: rows, onItem: (i) => tripOptions(i),
    buttons: [{ label: 'Close' }, { label: 'Plan a trip…', fn: () => { plan = newPlan(); setTimeout(showPlanner, 0); } }, { label: 'Import / export…', fn: () => { setTimeout(tripFileMenu, 0); } }, { label: 'Save current trip', primary: true, fn: () => { setTimeout(saveCurrentTrip, 0); } }],
  });
}
function tripOptions(i) {
  const list = loadTrips(), t = list[i]; if (!t) return;
  const items = [];
  if (t.start) items.push('Drive this trip (to its start first)');
  items.push(t.start ? 'Drive from here (skip its start)' : 'Start this trip from here');
  items.push('View / edit the plan', 'Export this trip…', 'Rename', 'Delete');
  modal({
    title: t.name, items,
    onItem: (k) => {
      const what = items[k];
      if (what.startsWith('Drive this trip')) startSavedTrip(t, true);
      else if (what.startsWith('Drive from here') || what.startsWith('Start this trip')) startSavedTrip(t);
      else if (what.startsWith('View')) editSavedTrip(t);
      else if (what.startsWith('Export')) exportTrips([t], t.name);
      else if (what === 'Rename') modal({ title: 'Rename trip', input: { value: t.name }, buttons: [{ label: 'Cancel' }, { label: 'Rename', primary: true, fn: (v) => {
        const name = (v || '').trim(); if (!name || name === t.name) return;
        const l2 = loadTrips().filter((x, idx) => idx === i || x.name !== name);
        const at = l2.findIndex((x) => x.name === t.name); if (at >= 0) l2[at] = { ...t, name };
        ls.set('trips', l2); toast('Renamed to: ' + name);
      } }] });
      else { list.splice(i, 1); ls.set('trips', list); toast('Deleted: ' + t.name); }
    },
    buttons: [{ label: 'Cancel' }],
  });
}
function startSavedTrip(t, viaStart = false) {
  if (!map) { toast('Map not loaded yet'); return; }
  if (!hasCarPosition()) { toast(noPositionText(car && car.status)); return; }
  if (routing) { toast('Still planning - try again in a moment'); return; }
  const md = ROUTE_MODES.find((m) => m.key === t.mode); if (md) setRouteMode(md, false);
  waypoints = t.stops.map((w) => ({ ...w })); resume = null;
  // a planned trip begins at its own start: drive there first unless the car is already close to it
  if (viaStart && t.start && Math.hypot(t.start.x - motion.x, t.start.z - motion.z) > 300) waypoints.unshift({ x: t.start.x, z: t.start.z, name: t.start.name });
  computeRoute(t.dest.x, t.dest.z, t.dest.name, { announce: true, keepStops: true });
}

// ----------------------------------------------------------------------- avoid / long-press --
function avoidRoadAt(x, z) {
  avoidPoints.push({ x, z }); ls.set('avoid', avoidPoints);
  applyBlocks();
  toast('Avoiding the road here (' + avoidPoints.length + ' avoided in total)');
  voice.say('Avoiding that road'); rerouteForModeChange();
}
/** The road at (x, z) cannot be driven in the game (a gate, a closed track, a road the game lacks): never route on it again. */
function markNotDrivable(x, z) {
  const r = router, m = map;
  if (!r || !m) return;
  const snap = r.snap(x, z, null, 30);
  if (!snap) { toast('There is no road here'); return; }
  const e = snap.de >> 1, wayId = m.eWayId[e], text = m.roadText(e);
  const [lat, lon] = frameToLatLon(m.frame, x, z);
  if (!notDrivable.some((n) => n.wayId === wayId)) {
    notDrivable.push({ wayId, lat: Math.round(lat * 1e6) / 1e6, lon: Math.round(lon * 1e6) / 1e6, note: text || '' });
    ls.set('notDrivable', notDrivable);
  }
  applyBlocks();
  toast('Marked as not drivable: ' + (text || 'this road') + ' (' + notDrivable.length + ' in total)');
  voice.say('Marked as not drivable');
  rerouteForModeChange();
}
function clearNotDrivable() {
  notDrivable = []; ls.set('notDrivable', []);
  applyBlocks();
  toast('Not drivable roads cleared'); rerouteForModeChange();
}
function exportNotDrivable() {
  if (!notDrivable.length) { toast('No roads are marked as not drivable'); return; }
  downloadText('not-drivable.json', JSON.stringify(notDrivable, null, 2));
  toast('Exported ' + notDrivable.length + ' roads');
}
function clearAvoid() { avoidPoints = []; ls.set('avoid', []); applyBlocks(); toast('Avoided roads cleared'); rerouteForModeChange(); }
mapView.onLongPress = (x, z) => {
  if (mapView.planMode) { planPointMenu(x, z); return; }
  const canStop = hasDest && nav && nav.active;
  const items = canStop ? ['Navigate here', 'Add as waypoint', 'Avoid road here', 'Not drivable in the game'] : ['Navigate here', 'Avoid road here', 'Not drivable in the game'];
  modal({
    title: 'This point on the map', items, buttons: [{ label: 'Cancel' }],
    onItem: (i) => {
      const it = items[i];
      if (it === 'Navigate here') computeRoute(x, z, 'Selected point', { announce: true });
      else if (it === 'Add as waypoint') addWaypoint(x, z, 'Selected point');
      else if (it === 'Not drivable in the game') markNotDrivable(x, z);
      else avoidRoadAt(x, z);
    },
  });
};

// ------------------------------------------------------------------------------- search --
function showSearch(asWaypoint = false, query = '') {
  if (!search) { toast('Map not loaded yet'); return; }
  searchDialog(asWaypoint ? 'Add waypoint' : 'Navigate to', query, (h) => {
    if (asWaypoint) addWaypoint(h.x, h.z, h.title);
    else if (hasDest && nav && nav.active) {
      modal({ title: h.title, items: ['Add as waypoint', 'New destination (replace route)'], buttons: [{ label: 'Cancel' }],
        onItem: (k) => { if (k === 0) addWaypoint(h.x, h.z, h.title); else computeRoute(h.x, h.z, h.title, { announce: true }); } });
    } else computeRoute(h.x, h.z, h.title, { announce: true });
  });
}
/** Type an address, street, town or place; the hits (as text, "title — subtitle") update as you type. Enter picks the first. */
function searchDialog(title, query, onPick, onCancel) {
  let shown = [];
  const dlg = modal({
    title, input: { placeholder: 'Address, street, town or place', value: query }, items: [],
    onItem: (i) => { const h = shown[i]; if (h) onPick(h); },
    buttons: [{ label: 'Cancel', fn: onCancel }],
  });
  const refresh = () => { shown = search.find(dlg.input.value, 50); dlg.renderItems(shown.map((h) => h.title + '  —  ' + h.subtitle)); };
  dlg.input.addEventListener('input', refresh);
  dlg.input.addEventListener('keydown', (e) => { if (e.key === 'Enter' && shown.length) { dlg.close(); onPick(shown[0]); } });
  refresh();
  return dlg;
}

/** Routes to the Nordschleife (the Touristenfahrten entry): a destination only, the route never runs along the circuit. */
function routeToNordschleife() {
  const ns = map && map.nordschleife;
  if (!ns) { toast('Map not loaded yet'); return; }
  computeRoute(ns.x, ns.z, 'Nordschleife', { announce: true });
}

// ----------------------------------------------------------------------------------- POI --
function nearestPois(type, limit) {
  if (!map) return [];
  const x = motion.x, z = motion.z, b = motion.bearing;
  const fx = Math.sin(b), fz = -Math.cos(b), rx = Math.cos(b), rz = Math.sin(b);
  const hits = [];
  for (const p of map.pois) {
    if (p.type !== type) continue;
    const dx = p.x - x, dz = p.z - z;
    if (dx > 15000 || dx < -15000 || dz > 15000 || dz < -15000) continue;
    const d = Math.hypot(dx, dz);
    hits.push({ poi: p, dist: d, ahead: (dx * fx + dz * fz) / Math.max(d, 1), right: (dx * rx + dz * rz) / Math.max(d, 1) });
  }
  hits.sort((a, c) => (a.ahead < -0.3 ? a.dist * 2 : a.dist) - (c.ahead < -0.3 ? c.dist * 2 : c.dist)); // things behind count double
  return hits.slice(0, limit);
}
const direction = (h) => (h.ahead > 0.5 ? 'ahead' : h.ahead < -0.5 ? 'behind' : h.right > 0 ? 'to the right' : 'to the left');
function showPoiPicker() {
  if (!map) { toast('Map not loaded yet'); return; }
  const types = [POI.FUEL, POI.PARKING];
  modal({ title: 'Find nearby', items: types.map((t) => POI_LABEL[t]), onItem: (i) => showPoiList(types[i]), buttons: [{ label: 'Cancel' }] });
}
function showPoiList(type) {
  if (!hasCarPosition()) { toast(noPositionText(car && car.status)); return; }
  const hits = nearestPois(type, 15);
  if (!hits.length) { toast('No ' + POI_LABEL[type].toLowerCase() + ' within range'); return; }
  modal({
    title: POI_LABEL[type] + 's nearby', items: hits.map((h) => POI_LABEL[type] + '  –  ' + Units.short(h.dist) + ' ' + direction(h)),
    onItem: (i) => computeRoute(hits[i].poi.x, hits[i].poi.z, POI_LABEL[type], { announce: true, isPoi: true }), buttons: [{ label: 'Cancel' }],
  });
}

function updatePlace(now) {
  if (now - lastPlaceCheck < 2000 || !map) return;
  lastPlaceCheck = now;
  let best = null, bd = 4000;
  for (const c of map.cities) {
    const dx = c.x - motion.x, dz = c.z - motion.z;
    if (dx > bd || dx < -bd || dz > bd || dz < -bd) continue;
    const d = Math.hypot(dx, dz); if (d < bd) { bd = d; best = c; }
  }
  place = best ? 'Near ' + best.name : '';
}

// ------------------------------------------------------------------------- trip screen --
function resetDrive() { driveBase = motion.travelled; driveMs = 0; driveMaxKmh = 0; }
function trackDrive(s, now) {
  const dt = Math.min(2000, Math.max(0, now - lastDriveMs)); lastDriveMs = now;
  if (s.status !== 'driving') return;
  if (s.speedKmh > 3) driveMs += dt;
  driveMaxKmh = Math.max(driveMaxKmh, s.speedKmh);
}
function toggleTrip() {
  tripOpen = !tripOpen;
  const show = tripOpen;
  $('trip').style.display = show ? 'block' : 'none';
  for (const id of ['zoom', 'compass', 'banner', 'bottom', 'status']) $(id).style.display = show ? 'none' : (id === 'zoom' || id === 'banner' || id === 'bottom' ? 'flex' : 'block');
  $('recentre').style.display = !show && mapView.free ? 'block' : 'none';
  $('btnTrip').textContent = show ? 'Map' : 'Trip';
  if (show) { setLanes(null); updateTrip(); }
}
const row = (k, v) => '<div class="row"><span>' + k + '</span><b>' + v + '</b></div>';
const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
function updateTrip() {
  const el = $('trip'), n = nav;
  const routingNow = n && n.active && routeRemainingM >= 0;
  let html = '<h2>TRIP</h2><div class="cards">';
  let rc = '<h3>ROUTE</h3>' + row('Destination', esc(hasDest ? destName : 'none'));
  if (routingNow) {
    rc += row('Remaining', Units.short(routeRemainingM)) + row('Time left', formatDuration(routeEtaS / 60)) + row('Arrive', clockAfter(routeEtaS));
    if (lastNextText) rc += row('Next', esc(lastNextText.charAt(0).toUpperCase() + lastNextText.slice(1)));
  }
  rc += row('Route type', routeMode.label);
  html += '<div class="card">' + rc + '</div>';
  const drivenM = Math.max(0, motion.travelled - driveBase);
  const avg = driveMs > 1000 ? drivenM / (driveMs / 1000) * 3.6 : 0;
  let tc = '<h3>THIS DRIVE</h3>' + row('Distance driven', Units.short(drivenM)) + row('Driving time', formatDuration(driveMs / 60000)) +
    row('Average speed', Units.speedText(avg)) + row('Top speed', Units.speedText(driveMaxKmh));
  if (place) tc += row('Location', esc(place.replace(/^Near /, '')));
  html += '<div class="card">' + tc + '</div></div>';
  html += '<div style="margin-top:10px"><button class="inline" id="tripReset">Reset this drive</button></div>';
  el.innerHTML = html;
  const rb = $('tripReset'); if (rb) rb.onclick = () => { resetDrive(); updateTrip(); };
}

/** The router avoids this app's marked roads and the PC's; the map signs them all. */
function applyBlocks() {
  if (router) {
    router.setAvoid(avoidPoints.concat(sharedAvoid));
    router.setBlockedWays([...new Set(notDrivable.map((e) => e.wayId).concat(sharedNotDrivable.map((e) => e.wayId)))]);
  }
  const own = map ? notDrivable.filter((e) => Number.isFinite(e.lat) && Number.isFinite(e.lon)).map((e) => { const [x, z] = latLonToFrame(map.frame, e.lat, e.lon); return { x, z, kind: 0 }; }) : [];
  mapView.marks = own.concat(sharedNotDrivable.map((e) => ({ x: e.x, z: e.z, kind: 0 })), avoidPoints.concat(sharedAvoid).map((a) => ({ x: a.x, z: a.z, kind: 1 })));
}

// ------------------------------------------------------------- mirrored from the PC (/api/shared) --
async function pollShared() {
  let sh = null;
  try { const r = await fetch('/api/shared', { cache: 'no-store' }); if (r.ok) sh = await r.json(); } catch (e) { return; }
  applyShared(sh);
}
function applyShared(sh) {
  const a = sharedAction(sh, sharedRev, mirrored);
  if (!a) return;
  sharedRev = sh.rev;
  const ok = (p) => p && Number.isFinite(p.x) && Number.isFinite(p.z);
  sharedNotDrivable = Array.isArray(sh.notDrivable) ? sh.notDrivable.filter((e) => ok(e) && Number.isFinite(e.wayId)) : [];
  sharedAvoid = Array.isArray(sh.avoid) ? sh.avoid.filter(ok).map((p) => ({ x: p.x, z: p.z })) : [];
  applyBlocks();
  if (a.kind === 'clear') { cancelRoute(); toast('Trip ended on the PC'); return; }
  if (a.kind === 'none') { rerouteForModeChange(); return; }   // the PC's marked roads may have changed: the trip here avoids them too
  const t = a.trip;
  if (!ok(t.dest)) return;
  const md = ROUTE_MODES.find((m) => m.key === t.mode);
  if (md && md !== routeMode) setRouteMode(md, false);
  waypoints = (Array.isArray(t.stops) ? t.stops.filter(ok) : []).map((w) => ({ x: w.x, z: w.z, name: String(w.name || 'Waypoint') }));
  resume = null;
  if (a.kind === 'start') {
    if (hasCarPosition()) computeRoute(t.dest.x, t.dest.z, String(t.dest.name || 'Destination'), { announce: true, keepStops: true });
    else { hasDest = true; destIsPoi = false; destX = t.dest.x; destZ = t.dest.z; destName = String(t.dest.name || 'Destination'); syncStops(); pendingReroute = true; toast('Trip from the PC: ' + destName); }
  } else {
    syncStops();
    if (hasCarPosition() && hasDest) computeRoute(t.dest.x, t.dest.z, destName, { reroute: true }); else pendingReroute = true;
  }
  mirrored = { x: t.dest.x, z: t.dest.z };
}
setInterval(pollShared, 2000);

// ------------------------------------------------------------------------------ settings --
function setRouteMode(md, reroute = true) {
  routeMode = md; ls.set('mode', md.key); $('btnMode').textContent = md.short;
  if (router) router.mode = md;
  if (reroute) rerouteForModeChange();
}
function showSettings() {
  modal({
    title: 'Settings',
    build: (body) => {
      const h = (t) => { const d = document.createElement('div'); d.innerHTML = '<b>' + t + '</b>'; d.style.margin = '10px 0 2px'; body.appendChild(d); };
      h('Route type');
      ROUTE_MODES.forEach((md) => {
        const l = document.createElement('label');
        l.innerHTML = '<input type="radio" name="rm" value="' + md.key + '"' + (md.key === routeMode.key ? ' checked' : '') + '> ' + md.help;
        body.appendChild(l);
      });
      const clr = document.createElement('button'); clr.className = 'inline'; clr.textContent = 'Clear avoided roads (' + avoidPoints.length + ')';
      clr.onclick = () => { clearAvoid(); clr.textContent = 'Clear avoided roads (0)'; }; body.appendChild(clr);
      const nd = document.createElement('div'); nd.style.marginTop = '8px'; nd.textContent = 'Not drivable roads: ' + notDrivable.length; body.appendChild(nd);
      const ndx = document.createElement('button'); ndx.className = 'inline'; ndx.textContent = 'Export'; ndx.onclick = exportNotDrivable; body.appendChild(ndx);
      const ndc = document.createElement('button'); ndc.className = 'inline'; ndc.textContent = 'Clear';
      ndc.onclick = () => { clearNotDrivable(); nd.textContent = 'Not drivable roads: 0'; }; body.appendChild(ndc);
      h('Voice');
      const vl = document.createElement('label'); vl.innerHTML = '<input type="checkbox" id="setVoice"' + (voice.enabled ? ' checked' : '') + '> Voice guidance'; body.appendChild(vl);
      ['Speak on this device', 'Speak on the PC (headset, via the Windows app)', 'Speak on both'].forEach((t, i) => {
        const l = document.createElement('label'); l.innerHTML = '<input type="radio" name="vo" value="' + i + '"' + (voice.output === i ? ' checked' : '') + '> ' + t; body.appendChild(l);
      });
      const tv = document.createElement('button'); tv.className = 'inline'; tv.textContent = 'Test voice';
      tv.onclick = () => { const sel = body.querySelector('input[name=vo]:checked'); voice.output = sel ? parseInt(sel.value, 10) : 0; voice.unlock(); voice.say('Voice guidance is working.'); }; body.appendChild(tv);
      h('Units');
      [['metric', 'Metric: km, km/h, metres'], ['imperial', 'Imperial: miles, mph, feet']].forEach(([id, t]) => {
        const l = document.createElement('label'); l.innerHTML = '<input type="radio" name="un" value="' + id + '"' + (Units.choice === id ? ' checked' : '') + '> ' + t; body.appendChild(l);
      });
      h('Map style');
      [['osm', 'OpenStreetMap'], ['dark', 'Dark']].forEach(([id, t]) => {
        const l = document.createElement('label'); l.innerHTML = '<input type="radio" name="ms" value="' + id + '"' + (mapView.style === id ? ' checked' : '') + '> ' + t; body.appendChild(l);
      });
      const help = document.createElement('div'); help.style.cssText = 'font-size:12px;color:#aab3c0;margin-top:10px';
      help.textContent = 'The car position and the map come from AC EVO GPS on your PC. On iPad: Settings > Display > Auto-Lock > Never, and use Share > Add to Home Screen for a full-screen app.';
      body.appendChild(help);
    },
    buttons: [{ label: 'Cancel' }, { label: 'Save + reload map', fn: () => { saveSettings(); loadMap(); } }, { label: 'Save', primary: true, fn: saveSettings }],
  });
}
function saveSettings() {
  const body = $('modal');
  const rm = body.querySelector('input[name=rm]:checked');
  const md = rm && ROUTE_MODES.find((m) => m.key === rm.value);
  const un = body.querySelector('input[name=un]:checked');
  if (un && un.value !== Units.choice) {
    Units.choice = un.value;
    $('speedUnit').textContent = Units.speedUnit;
    if (tripOpen) updateTrip(); navTick();
  }
  const ms = body.querySelector('input[name=ms]:checked');
  if (ms) setMapStyle(ms.value);
  const vo = body.querySelector('input[name=vo]:checked');
  if (vo) { voice.output = parseInt(vo.value, 10); ls.set('voice_out', voice.output); }
  voice.enabled = !!($('setVoice') || {}).checked; ls.set('voice', voice.enabled); updateVoiceButton();
  if (md && md.key !== routeMode.key) setRouteMode(md);
}
// the Windows app that serves this page knows whether a newer version exists
fetch('/update', { cache: 'no-store' }).then((r) => (r.ok ? r.json() : null)).then((j) => {
  if (j && j.available) toast('Update ' + j.version + ' of the Windows app is available (you have ' + j.current + ')');
}).catch(() => {});
function updateVoiceButton() { $('btnVoice').textContent = voice.enabled ? 'Voice on' : 'Voice off'; }

// ---------------------------------------------------------------------------------- wiring --
$('btnTrip').onclick = toggleTrip;
$('btnSearch').onclick = () => showSearch(false);
$('btnRing').onclick = routeToNordschleife;
$('btnStops').onclick = showStops;
$('btnTrips').onclick = showTrips;
$('btnPlan').onclick = () => showPlanner();
$('btnMode').onclick = () => { const next = ROUTE_MODES[(ROUTE_MODES.indexOf(routeMode) + 1) % ROUTE_MODES.length]; setRouteMode(next); toast('Route mode: ' + next.label); voice.say(next.label + ' routing'); };
$('btnVoice').onclick = () => { voice.enabled = !voice.enabled; ls.set('voice', voice.enabled); updateVoiceButton(); voice.unlock(); if (voice.enabled) voice.say('Voice on'); };
$('btnPoi').onclick = showPoiPicker;
$('btnStop').onclick = cancelRoute;
$('btnSettings').onclick = showSettings;
$('zIn').onclick = () => mapView.zoomBy(1.3);
$('zOut').onclick = () => mapView.zoomBy(1 / 1.3);
$('recentre').onclick = () => mapView.recentre();
mapView.onFreeChanged = (f) => { $('recentre').style.display = f && !tripOpen && !mapView.planMode ? 'block' : 'none'; };
$('btnMode').textContent = routeMode.short; updateVoiceButton();
$('speedUnit').textContent = Units.speedUnit;

function frame() {
  if (motion.haveFix) {
    const [x, z] = motion.predicted(performance.now());
    mapView.truckX = x; mapView.truckZ = z; mapView.bearing = motion.bearing;
  }
  const bar = $('bottom');   // the attribution stays above the bottom bar
  mapView.bottomInset = bar && bar.style.display !== 'none' ? (Number(bar.offsetHeight) || 0) + 8 : 0;
  mapView.draw();
  Compass.draw($('compass'), mapView.viewBearing, mapView.hasFix);
  requestAnimationFrame(frame);
}
layout();
setBannerMessage(null); clearManeuver();
requestAnimationFrame(frame);
telemetry.start();
loadMap();
