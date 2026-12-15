import { test } from 'node:test';
import assert from 'node:assert/strict';
import { load, plain } from './load.mjs';
import { expect } from './fixture.mjs';

const T = () => load(['units.js', 'mapdata.js', 'router.js', 'telemetry.js'], ['parseCarState', 'statusText', 'noPositionText', 'TelemetryClient']);
const tick = () => new Promise((r) => setImmediate(r));

test('Parses_the_windows_app_json', () => {
  const { parseCarState } = T();
  const d = plain(parseCarState(expect.telemetry.driving));
  assert.deepEqual(d, { connected: true, paused: false, status: 'driving', hasPosition: true, x: 120.5, y: 0, z: -340.25, reportedHeadingDeg: 0.75, speedKmh: 87.5, speedLimitKmh: 70 });
  const n = parseCarState(expect.telemetry.noCalibration);
  assert.equal(n.status, 'noCalibration');
  assert.equal(n.hasPosition, false);
  assert.equal(n.connected, false);
});

test('Status_texts_match_the_windows_app', () => {
  const { statusText, noPositionText } = T();
  assert.equal(statusText('notRunning', 'Adenau'), 'AC EVO not running');
  assert.equal(statusText('inMenus', 'Adenau'), 'In the menus');
  assert.equal(statusText('notFreeRoam', 'Adenau'), 'Not in free roam');
  assert.equal(statusText('paused', 'Adenau'), 'Paused');
  assert.equal(statusText('noCalibration', 'Adenau'), 'No calibration — position unknown');
  assert.equal(statusText('driving', 'Near Adenau'), 'Near Adenau');
  assert.equal(noPositionText('noCalibration'), "No calibration for the game yet, so the car's position is unknown (Trips > Plan a trip works without it)");
  assert.equal(noPositionText('notRunning'), 'AC EVO not running - start free roam (Trips > Plan a trip works without the game)');
  assert.equal(noPositionText(null), 'AC EVO not running - start free roam (Trips > Plan a trip works without the game)');
  assert.equal(noPositionText('inMenus'), 'No car position yet - drive in free roam (Trips > Plan a trip works without the game)');
});

test('Missing_fields_read_as_not_running', () => {
  const { parseCarState } = T();
  const s = plain(parseCarState({}));
  assert.equal(s.status, 'notRunning');
  assert.equal(s.hasPosition, false);
  for (const k of ['x', 'y', 'z', 'reportedHeadingDeg', 'speedKmh', 'speedLimitKmh']) assert.equal(s[k], 0, k);
  assert.equal(parseCarState({ game: { status: 'warp' } }).status, 'notRunning');
});

test('Unreachable_pc_keeps_the_route_and_says_so', async () => {
  const states = [], texts = [];
  const g = load(['units.js', 'mapdata.js', 'router.js', 'telemetry.js'], ['TelemetryClient'], { fetch: () => Promise.reject(new TypeError('Failed to fetch')) });
  const c = new g.TelemetryClient((s) => states.push(s), (t) => texts.push(t));
  c.start();
  await tick(); await tick();
  assert.deepEqual(texts, ["Can't reach AC EVO GPS on the PC - retrying"]);
  assert.equal(states.length, 0);
});

test('A_503_means_ac_evo_is_not_running', async () => {
  const states = [], texts = [];
  const g = load(['units.js', 'mapdata.js', 'router.js', 'telemetry.js'], ['TelemetryClient'], { fetch: async () => new Response('{"error":"no data"}', { status: 503 }) });
  const c = new g.TelemetryClient((s) => states.push(s), (t) => texts.push(t));
  c.start();
  for (let i = 0; i < 5; i++) await tick();
  assert.equal(texts.length, 0);
  assert.equal(states.length, 1);
  assert.equal(states[0].status, 'notRunning');
});
