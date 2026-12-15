import { test } from 'node:test';
import assert from 'node:assert/strict';
import { plain } from './load.mjs';
import { expect, fixtureMap } from './fixture.mjs';

const TURN = { KeepLeft: 'KEEP_LEFT', KeepRight: 'KEEP_RIGHT', BearLeft: 'BEAR_LEFT', BearRight: 'BEAR_RIGHT', TurnLeft: 'TURN_LEFT',
  TurnRight: 'TURN_RIGHT', UTurn: 'UTURN', Roundabout: 'ROUNDABOUT', Arrive: 'ARRIVE' };
const N = () => fixtureMap(['router.js', 'navigator.js'], ['Router', 'ROUTE_MODES', 'Navigator', 'Turn']);

/** A navigator on one expect.routes case, routed as the C# fixture writer does. */
function navOn(g, c) {
  const r = new g.Router(g.map);
  r.mode = g.ROUTE_MODES.byKey(c.mode);
  const snap = r.snap(c.start.x, c.start.z, c.start.heading);
  const remaining = g.map.eLen[snap.de >> 1] - snap.along;
  const nav = new g.Navigator(g.map, r);
  nav.setRoute(r.route(snap.de, remaining, r.nearestMainNode(c.dest.x, c.dest.z)), remaining);
  return nav;
}

test('Maneuvers_match_the_windows_app', async () => {
  const g = await N();
  for (const c of expect.routes) {
    const nav = navOn(g, c);
    const got = plain(nav.maneuvers.map((m) => ({ turn: m.turn, exitNo: m.exitNo, onto: m.onto ?? null, towards: m.towards ?? null, atM: Math.round(m.atM * 100) / 100 })));
    const want = c.maneuvers.map((m) => ({ turn: TURN[m.turn], exitNo: m.exitNo, onto: m.onto, towards: m.towards, atM: m.atM }));
    assert.equal(got.length, want.length, c.name + ' maneuver count');
    got.forEach((m, i) => {
      assert.deepEqual({ ...m, atM: 0 }, { ...want[i], atM: 0 }, `${c.name} maneuver ${i}`);
      assert.ok(Math.abs(m.atM - want[i].atM) <= 0.5, `${c.name} maneuver ${i} at ${m.atM} vs ${want[i].atM}`);
    });
    const st = nav.update(c.probe.x, c.probe.z, c.probe.speedMps, 1000);
    assert.equal(st.speech, c.speech, c.name + ' first prompt');
  }
});

test('Off_route_needs_two_seconds', async () => {
  const g = await N();
  const c = expect.routes.find((x) => x.name === 'tjunction');
  const nav = navOn(g, c);
  const far = [c.probe.x + 200, c.probe.z];
  assert.equal(nav.update(...far, 20, 10000).offRoute, false);
  assert.equal(nav.update(...far, 20, 11999).offRoute, false, 'not yet at 1999 ms');
  assert.equal(nav.update(...far, 20, 12000).offRoute, true, 'off route after 2000 ms');
  assert.equal(nav.update(c.probe.x, c.probe.z, 20, 12100).offRoute, false, 'back on it');
  assert.equal(nav.update(...far, 20, 12200).offRoute, false, 'the clock starts again');
});

test('Quiet_at_parking_speed', async () => {
  const g = await N();
  const c = expect.routes.find((x) => x.name === 'tjunction');
  const nav = navOn(g, c);
  const e = nav.route[0] >> 1;
  g.map.eSpeed[e] = 20;   // a living street
  // 200 m before the turn: the first prompt is due at any speed below 11 m/s
  assert.equal(nav.update(0, 100, 2, 1000).speech, null, 'creeping: nothing said');
  assert.equal(nav.update(0, 100, 3, 1100).speech, null, 'the stage was used up, so it is not said later either');
  const other = navOn(g, c);
  assert.match(other.update(0, 100, 3, 1000).speech, /^In \d+ meters, turn left onto B 258/, 'at 3 m/s it is said');
});

test('No_prompt_where_the_road_just_continues', async () => {
  const g = await N();
  const c = expect.routes.find((x) => x.name === 'parallel-fastest');
  const nav = navOn(g, c);
  assert.deepEqual(plain(nav.maneuvers.map((m) => m.turn)), ['ARRIVE']);
  assert.equal(nav.update(c.probe.x, c.probe.z, 20, 1000).speech, null);
});
