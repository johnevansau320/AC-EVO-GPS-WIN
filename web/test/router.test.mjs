import { test } from 'node:test';
import assert from 'node:assert/strict';
import { plain } from './load.mjs';
import { expect, fixtureMap } from './fixture.mjs';

const R = () => fixtureMap(['router.js'], ['Router', 'ROUTE_MODES', 'frameToLatLon']);

/** Routes one expect.routes case as the C# fixture writer does. */
function routeCase(g, c) {
  const r = new g.Router(g.map);
  r.mode = g.ROUTE_MODES.byKey(c.mode);
  const snap = r.snap(c.start.x, c.start.z, c.start.heading);
  const dest = r.nearestMainNode(c.dest.x, c.dest.z);
  const remaining = g.map.eLen[snap.de >> 1] - snap.along;
  return { r, snap, dest, remaining, res: r.route(snap.de, remaining, dest) };
}

test('Routes_match_the_windows_app', async () => {
  const g = await R();
  assert.equal(expect.routes.length, 4);
  for (const c of expect.routes) {
    const { snap, dest, remaining, res } = routeCase(g, c);
    assert.equal(snap.de, c.startDe, c.name + ' start');
    assert.equal(dest, c.dest.node, c.name + ' destination node');
    assert.ok(Math.abs(remaining - c.remaining) <= 0.01, c.name + ' remaining');
    assert.deepEqual(plain(Array.from(res.edges)), c.edges, c.name + ' edges');
    assert.ok(Math.abs(res.lengthM - c.lengthM) <= 0.5, `${c.name} length ${res.lengthM} vs ${c.lengthM}`);
    assert.ok(Math.abs(res.timeS - c.timeS) <= 0.5, `${c.name} time ${res.timeS} vs ${c.timeS}`);
  }
});

test('Scenic_takes_the_residential_road', async () => {
  const g = await R();
  const fast = routeCase(g, expect.routes.find((c) => c.name === 'parallel-fastest')).res;
  const scenic = routeCase(g, expect.routes.find((c) => c.name === 'parallel-scenic')).res;
  const ways = (res) => Array.from(res.edges).map((de) => g.map.eWayId[de >> 1]);
  assert.ok(ways(fast).includes(90) && !ways(fast).includes(91), 'Fastest keeps to the L 10');
  assert.ok(ways(scenic).includes(91) && !ways(scenic).includes(90), 'Scenic takes the Talweg');
  assert.equal(g.ROUTE_MODES.byKey('HEAVY').key, 'FASTEST');
  assert.deepEqual(plain(g.ROUTE_MODES.map((m) => [m.key, m.factors])), [['FASTEST', [1, 1, 1, 1]], ['SCENIC', [0.8, 0.8, 1.6, 2.8]]]);
});

test('Blocked_way_is_avoided_and_cleared', async () => {
  const g = await R();
  const c = expect.routes.find((x) => x.name === 'parallel-fastest');
  const ways = (res) => Array.from(res.edges).map((de) => g.map.eWayId[de >> 1]);
  const { r, snap, dest, remaining } = routeCase(g, c);
  r.setBlockedWays(new Set([90]));
  assert.ok(ways(r.route(snap.de, remaining, dest)).includes(91), 'the blocked L 10 is avoided');
  r.setAvoid([]);   // changing the avoided points keeps the blocked ways
  assert.ok(!ways(r.route(snap.de, remaining, dest)).includes(90), 'still blocked after setAvoid');
  r.setBlockedWays(new Set());
  assert.ok(ways(r.route(snap.de, remaining, dest)).includes(90), 'cleared');
});

test('Speed_limits_match_the_windows_app', async () => {
  const g = await R();
  const r = new g.Router(g.map);
  for (const p of expect.speedLimits) assert.equal(r.speedLimitAt(p.x, p.z, p.heading), p.kmh, `at ${p.x},${p.z}`);
});

test('Lat_lon_matches_the_windows_app', async () => {
  const g = await R();
  for (const p of expect.latLon) {
    const [lat, lon] = g.frameToLatLon(g.map.frame, p.x, p.z);
    assert.ok(Math.abs(lat - p.lat) <= 1e-7 && Math.abs(lon - p.lon) <= 1e-7, `${p.x},${p.z}: ${lat},${lon} vs ${p.lat},${p.lon}`);
  }
});

test('Lat_lon_converts_back_to_the_map_frame', async () => {
  const g = await fixtureMap(['router.js'], ['frameToLatLon', 'latLonToFrame']);
  for (const p of expect.latLon) {
    const [x, z] = g.latLonToFrame(g.map.frame, p.lat, p.lon);
    assert.ok(Math.abs(x - p.x) < 0.01 && Math.abs(z - p.z) < 0.01, `${p.lat},${p.lon}: ${x},${z} vs ${p.x},${p.z}`);
  }
});
