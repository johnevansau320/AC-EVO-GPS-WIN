import { test } from 'node:test';
import assert from 'node:assert/strict';
import { load, indexScripts, run, memoryStorage } from './load.mjs';
import { bin } from './fixture.mjs';

const tick = () => new Promise((r) => setTimeout(r, 2));
async function until(fn, what) { for (let i = 0; i < 500; i++) { if (fn()) return; await tick(); } assert.fail('timed out waiting for ' + what); }

test('Map_version_change_reloads_the_map', async () => {
  let version = '2026.12.15-1', mapLoads = 0;
  const intervals = [];
  const fetch = async (url) => {
    if (url === '/info') return new Response(JSON.stringify({ name: 'acevo-gps', mapVersion: version }), { headers: { 'Content-Type': 'application/json' } });
    if (url === '/map.bin') { mapLoads++; return new Response(bin, { headers: { 'Content-Length': String(bin.length) } }); }
    return new Response('{}', { status: 503 });
  };
  const g = load(indexScripts(), [], {
    fetch,
    setTimeout: (f, ms) => (ms <= 50 ? setTimeout(f, 0) : 0),   // the map loader's short pauses run; polls and toasts wait
    setInterval: (f, ms) => intervals.push({ f, ms }),
  });
  const toasts = [], routes = [];
  g.__ctx.__t = toasts; g.__ctx.__r = routes;
  run(g, 'toast = (t) => __t.push(t); computeRoute = (x, z, name, o) => __r.push([x, z, name, o])');
  await until(() => run(g, '!!map') && mapLoads === 1, 'the first map');
  const watch = intervals.find((i) => i.ms === 60000);
  assert.ok(watch, 'the map version is checked every 60 s');

  await watch.f(); await tick();
  assert.equal(mapLoads, 1, 'same version: nothing reloaded');

  run(g, "hasDest = true; destX = -3000; destZ = 0; destName = 'Adenau'");
  const before = run(g, 'map');
  version = '2026.12.16-1';
  await watch.f();
  await until(() => toasts.includes('Map updated to 2026.12.16-1'), 'the update toast');
  assert.equal(mapLoads, 2);
  assert.notEqual(run(g, 'map'), before, 'the new map is in use');
  assert.deepEqual(JSON.parse(JSON.stringify(routes)), [[-3000, 0, 'Adenau', { reroute: true }]], 'rerouted to the same place');
});

/** The page with the fixture map in use (no download), real short timers, and toasts and speech recorded. */
async function pageWithMap(extra = {}) {
  const { MapData } = load(['units.js', 'mapdata.js'], ['MapData']);
  const g = load(indexScripts(), [], { setTimeout: (f, ms) => (ms <= 50 ? setTimeout(f, 0) : 0), ...extra });
  g.__ctx.__m = await MapData.load(bin.buffer.slice(bin.byteOffset, bin.byteOffset + bin.length));
  const toasts = [], said = [];
  g.__ctx.__t = toasts; g.__ctx.__s = said;
  run(g, 'useMap(__m); toast = (t) => __t.push(t); voice.say = (t) => __s.push(t)');
  return { g, toasts, said };
}
const carAt = (status, x, z) => ({ connected: status !== 'notRunning', paused: status === 'paused', status, hasPosition: status === 'driving' || status === 'paused',
  x, y: 0, z, reportedHeadingDeg: 0, speedKmh: status === 'driving' ? 50 : 0, speedLimitKmh: 0 });

test('A_map_reload_while_held_reroutes_once_driving', async () => {
  const { g } = await pageWithMap();
  g.__ctx.__c = carAt('driving', 0, 400);
  run(g, 'onCar(__c)');
  run(g, "computeRoute(-3000, 0, 'Adenau', {})");
  await until(() => run(g, 'nav.active'), 'the first route');
  g.__ctx.__c = carAt('paused', 0, 400);
  run(g, 'onCar(__c); useMap(__m)');        // the map is reloaded (update, or Save + reload) while the game is paused
  assert.equal(run(g, 'nav.active'), false);
  g.__ctx.__c = carAt('driving', 0, 390);
  run(g, 'onCar(__c)');
  await until(() => run(g, 'nav.active'), 'the route on the new map');
  assert.equal(run(g, 'destName'), 'Adenau');
});

test('A_reroute_without_a_position_waits_quietly', async () => {
  const { g, toasts } = await pageWithMap();
  run(g, "hasDest = true; destX = -3000; destZ = 0; destName = 'Adenau'");
  run(g, "computeRoute(-3000, 0, 'Adenau', { reroute: true })");
  assert.deepEqual(toasts, [], 'nothing to tell: it waits for the car');
  g.__ctx.__c = carAt('driving', 0, 400);
  run(g, 'onCar(__c)');
  await until(() => run(g, 'nav.active'), 'the route once there is a position');
});

test('Trips_are_kept_for_the_session_in_private_browsing', async () => {
  const g = load(indexScripts(), [], { localStorage: memoryStorage(true) });
  run(g, "ls.set('trips', [{ name: 'T', mode: 'FASTEST', start: null, dest: { x: 1, z: 2, name: 'D' }, stops: [], len: 0 }])");
  assert.equal(run(g, 'loadTrips().length'), 1);
  assert.equal(run(g, "loadTrips()[0].name"), 'T');
  run(g, "loadTrips()[0].name = 'changed'");
  assert.equal(run(g, "loadTrips()[0].name"), 'T', 'a copy each time, as from storage');
});

test('Opening_the_page_while_paused_uses_the_real_position', async () => {
  const { g } = await pageWithMap();
  g.__ctx.__c = carAt('paused', 500, 0);
  run(g, 'onCar(__c)');
  assert.equal(run(g, 'motion.x'), 500); assert.equal(run(g, 'motion.z'), 0);
  assert.equal(run(g, 'hasCarPosition()'), true);
  assert.equal(run(g, 'mapView.hasFix'), true);
});

test('A_failed_first_map_load_is_tried_again', async () => {
  let served = false;
  const retries = [];
  const fetch = async (url) => {
    if (url === '/info') return new Response(JSON.stringify({ mapVersion: served ? 'v1' : null }));
    if (url === '/map.bin') return served ? new Response(bin) : new Response('no map', { status: 404 });
    return new Response('{}', { status: 503 });
  };
  const g = load(indexScripts(), [], { fetch, setTimeout: (f, ms) => (ms === 10000 ? retries.push(f) : ms <= 50 ? setTimeout(f, 0) : 0) });
  await until(() => retries.length === 1, 'a retry');
  assert.match(run(g, 'bannerMsg'), /No map is installed in AC EVO GPS on the PC yet/);
  served = true;
  retries[0]();
  await until(() => run(g, '!!map'), 'the map');
});

test('Map_style_setting_is_saved_and_applied', async () => {
  const { g } = await pageWithMap();
  assert.equal(run(g, 'mapView.style'), 'osm', 'OpenStreetMap is the default');
  run(g, "setMapStyle('dark')");
  assert.equal(run(g, 'mapView.style'), 'dark');
  assert.equal(run(g, "ls.get('map_style', null)"), 'dark');
  const store = memoryStorage();
  store.setItem('acevogps.map_style', JSON.stringify('x'));
  const g2 = load(indexScripts(), [], { localStorage: store, setTimeout: () => 0 });
  assert.equal(run(g2, 'mapView.style'), 'osm', 'an unknown stored style reads as osm');
});

test('Trip_planned_on_the_pc_is_mirrored', async () => {
  let shared = null;
  const intervals = [];
  const fetch = async (url) => {
    if (url === '/info') return new Response(JSON.stringify({ name: 'acevo-gps', mapVersion: '2026.12.16-1' }), { headers: { 'Content-Type': 'application/json' } });
    if (url === '/map.bin') return new Response(bin, { headers: { 'Content-Length': String(bin.length) } });
    if (url === '/api/shared') return shared ? new Response(JSON.stringify(shared), { headers: { 'Content-Type': 'application/json' } }) : new Response('{}', { status: 503 });
    return new Response('{}', { status: 503 });
  };
  const g = load(indexScripts(), [], { fetch, setTimeout: (f, ms) => (ms <= 50 ? setTimeout(f, 0) : 0), setInterval: (f, ms) => intervals.push({ f, ms }) });
  const routes = [];
  g.__ctx.__r = routes;
  await until(() => run(g, '!!map'), 'the map');
  run(g, 'toast = () => {}; car = { hasPosition: true, status: "driving" }; motion.haveFix = true; computeRoute = (x, z, name, o) => { __r.push([x, z, name, o]); hasDest = true; destX = x; destZ = z; destName = name; }');
  const poll = intervals.find((i) => i.ms === 2000);
  assert.ok(poll, 'the PC is asked every 2 s');

  shared = { rev: 'a', trip: { dest: { x: -3000, z: 0, name: 'Adenau' }, stops: [{ x: 10, z: 20, name: 'Fuel' }], mode: 'SCENIC' }, notDrivable: [{ wayId: 77, x: 1, z: 2 }], avoid: [{ x: 3, z: 4 }] };
  await poll.f();
  assert.deepEqual(JSON.parse(JSON.stringify(routes)), [[-3000, 0, 'Adenau', { announce: true, keepStops: true }]], 'the PC trip is started');
  assert.deepEqual(JSON.parse(run(g, 'JSON.stringify(waypoints)')), [{ x: 10, z: 20, name: 'Fuel' }]);
  assert.equal(run(g, 'routeMode.key'), 'SCENIC', 'with the PC\'s route mode');
  assert.deepEqual(JSON.parse(run(g, 'JSON.stringify(mapView.marks)')), [{ x: 1, z: 2, kind: 0 }, { x: 3, z: 4, kind: 1 }], 'the PC\'s marked roads are signed');

  await poll.f();
  assert.equal(routes.length, 1, 'nothing changed: nothing done');

  shared = { ...shared, rev: 'b', trip: { ...shared.trip, stops: [] } };
  await poll.f();
  assert.deepEqual(JSON.parse(JSON.stringify(routes[1])), [-3000, 0, 'Adenau', { reroute: true }], 'waypoint reached on the PC: quietly rerouted');

  shared = { ...shared, rev: 'c', trip: null };
  await poll.f();
  assert.equal(run(g, 'hasDest'), false, 'the trip ended on the PC: ended here too');
});
