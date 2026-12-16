import { test } from 'node:test';
import assert from 'node:assert/strict';
import { load, indexScripts, run } from './load.mjs';
import { expect, bin, buf, fixtureMap } from './fixture.mjs';

test('Raceway_detector_matches_the_windows_app', async () => {
  const g = await fixtureMap(['router.js', 'guidance.js'], ['Router', 'RacewayDetector']);
  const d = new g.RacewayDetector(g.map, new g.Router(g.map));
  assert.equal(expect.raceway.length, 20);
  for (const p of expect.raceway) assert.equal(d.onRaceway(p.x, p.z), p.onRaceway, `at ${p.x},${p.z}`);
});

test('Gate_holds_while_not_driving', () => {
  const g = load(['guidance.js'], ['GuidanceGate']);
  for (const s of ['notRunning', 'inMenus', 'notFreeRoam', 'paused', 'noCalibration']) assert.equal(new g.GuidanceGate().update(s, false, 0), 'hold', s);
  assert.equal(new g.GuidanceGate().update('driving', false, 0), 'guide');
});

test('Gate_holds_on_raceway_and_resumes', () => {
  const g = load(['guidance.js'], ['GuidanceGate']);
  const gate = new g.GuidanceGate();
  assert.equal(gate.update('driving', true, 0), 'onRaceway');
  assert.equal(gate.update('driving', false, 1000), 'onRaceway');
  assert.equal(gate.update('driving', false, 2999), 'onRaceway');
  assert.equal(gate.update('driving', false, 4100), 'guide');
  const again = new g.GuidanceGate();
  assert.equal(again.update('driving', true, 0), 'onRaceway');
  assert.equal(again.update('paused', true, 500), 'hold');
  assert.equal(again.update('driving', true, 600), 'onRaceway');
});

test('On_the_nordschleife_the_route_is_held', async () => {
  const g = load(indexScripts(), ['MapData']);
  g.__ctx.__m = await g.MapData.load(buf(bin));
  run(g, 'useMap(__m)');
  let now = 10000;
  g.__ctx.performance = { now: () => now };
  const said = [];
  g.__ctx.__said = said;
  run(g, 'voice.say = (t) => __said.push(t); navTick = () => __said.push("navTick")');
  const car = (x, z) => ({ connected: true, paused: false, status: 'driving', hasPosition: true, x, y: 0, z, reportedHeadingDeg: 90, speedKmh: 120, speedLimitKmh: 0 });
  g.__ctx.__car = car(-80, -3000);   // on the circuit (expect.raceway)
  run(g, 'onCar(__car)');
  assert.equal(run(g, "$('status').textContent"), 'On the Nordschleife');
  assert.deepEqual(said, [], 'no guidance on the circuit');
  g.__ctx.__car = car(0, 400);       // on the road south of the T junction
  now += 1000;
  run(g, 'onCar(__car)');
  assert.equal(run(g, "$('status').textContent"), 'On the Nordschleife', 'still held for 3 s after the circuit');
  now += 3000;
  run(g, 'onCar(__car)');
  assert.notEqual(run(g, "$('status').textContent"), 'On the Nordschleife');
  assert.deepEqual(said, ['navTick'], 'guidance runs again');
});

test('Shared_trip_from_the_pc_is_started_updated_or_ended', async () => {
  const g = await fixtureMap(['guidance.js'], ['sharedAction']);
  const trip = (x) => ({ dest: { x, z: 0, name: 'D' }, stops: [], mode: 'FASTEST' });
  assert.equal(g.sharedAction(null, null, null), null, 'no answer');
  assert.equal(g.sharedAction({ rev: 'a', trip: trip(5) }, 'a', null), null, 'nothing changed');
  assert.equal(g.sharedAction({ rev: 'a', trip: trip(5) }, null, null).kind, 'start', 'first answer with a trip');
  assert.equal(g.sharedAction({ rev: 'b', trip: trip(5) }, 'a', { x: 5, z: 0 }).kind, 'update', 'same destination: stops or mode changed');
  assert.equal(g.sharedAction({ rev: 'b', trip: trip(9) }, 'a', { x: 5, z: 0 }).kind, 'start', 'new destination');
  assert.equal(g.sharedAction({ rev: 'b', trip: null }, 'a', { x: 5, z: 0 }).kind, 'clear', 'the PC ended the mirrored trip');
  assert.equal(g.sharedAction({ rev: 'b', trip: null }, 'a', null).kind, 'none', 'the tablet\'s own trip stays');
});
