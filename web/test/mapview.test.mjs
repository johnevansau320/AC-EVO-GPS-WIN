import { test } from 'node:test';
import assert from 'node:assert/strict';
import { fixtureMap, expect } from './fixture.mjs';

/** A canvas whose 2D context records every call with the fill and stroke style in force at the time. */
function recordingCanvas() {
  const log = [];
  const state = { fillStyle: '#000', strokeStyle: '#000', font: '', lineWidth: 1 };
  const stack = [];
  const ctx = new Proxy(state, {
    get(t, k) {
      if (k in t) return t[k];
      if (k === 'measureText') return (s) => ({ width: String(s).length * 8 });
      if (k === 'save') return () => stack.push({ ...state });
      if (k === 'restore') return () => Object.assign(state, stack.pop() || {});
      if (k === 'createLinearGradient') return () => ({ addColorStop() {} });
      return (...args) => log.push({ op: k, args, fill: state.fillStyle, stroke: state.strokeStyle });
    },
    set(t, k, v) { t[k] = v; return true; },
  });
  const canvas = { clientWidth: 800, clientHeight: 600, width: 0, height: 0, style: {}, getContext: () => ctx, addEventListener() {}, setPointerCapture() {} };
  return { canvas, log };
}
class Path2D { moveTo() {} lineTo() {} closePath() {} arc() {} rect() {} }

async function view() {
  const g = await fixtureMap(['gfx.js', 'poiicons.js', 'mapview.js'], ['MapView', 'MAP_STYLES', 'clipBelow'], { Path2D });
  const rc = recordingCanvas();
  const mv = new g.MapView(rc.canvas);
  mv.resize(); mv.map = g.map;
  const frame = () => { rc.log.length = 0; mv.draw(); return rc.log.slice(); };
  return { g, mv, frame };
}
const ATTR = '© OpenStreetMap contributors';
const texts = (log) => log.filter((c) => c.op === 'fillText').map((c) => c.args[0]);
const carArrow = (log) => log.some((c) => c.op === 'fill' && c.fill === 'rgb(0,214,120)');

test('Attribution_is_drawn_every_frame', async () => {
  const { mv, frame } = await view();
  mv.showOverview(0, 0);
  assert.ok(texts(frame()).includes(ATTR), 'map without a position');
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = 400;
  assert.ok(texts(frame()).includes(ATTR), 'map following the car');
  mv.bottomInset = 90;
  const at = frame().find((c) => c.op === 'fillText' && c.args[0] === ATTR);
  assert.ok(at.args[2] < 600 - 90, 'above the bottom bar');
});

test('Raceway_is_stroked_before_roads', async () => {
  const { mv, frame } = await view();
  mv.style = 'dark';
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = -3000;
  const log = frame().filter((c) => c.op === 'stroke');
  const race = log.findIndex((c) => c.stroke === 'rgb(200,30,36)');
  const dash = log.findIndex((c, i) => i > race && c.stroke === '#fff');
  const road = log.findIndex((c) => c.stroke === '#1a202c');
  assert.ok(race >= 0, 'the Nordschleife is drawn');
  assert.ok(dash > race, 'with a white dash on top');
  assert.ok(road > dash, 'under the roads');
});

test('Shield_colours', async () => {
  const { mv, g, frame } = await view();
  g.map.roadLabels = [{ text: 'A 61', x: -150, z: 0 }, { text: 'B 258', x: 0, z: 0 }, { text: 'L 92', x: 150, z: 0 }];
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = 0;
  const log = frame();
  const shield = (t) => {
    const i = log.findIndex((c) => c.op === 'fillText' && c.args[0] === t);
    assert.ok(i > 0, t + ' drawn');
    const box = log.slice(0, i).reverse().find((c) => c.op === 'fill');
    const border = log.slice(0, i).reverse().find((c) => c.op === 'stroke');
    return [box.fill, border.stroke, log[i].fill];
  };
  assert.deepEqual(shield('A 61'), ['rgb(0,64,176)', '#fff', '#fff']);
  assert.deepEqual(shield('B 258'), ['rgb(255,204,0)', '#141414', '#141414']);
  assert.deepEqual(shield('L 92'), ['#fff', '#141414', '#141414']);
});

test('No_car_marker_without_a_position', async () => {
  const { mv, frame } = await view();
  mv.showOverview(0, 0);
  assert.equal(carArrow(frame()), false);
  mv.hasFix = true;
  assert.equal(carArrow(frame()), true);
});

test('Overview_follows_the_car_once_it_has_a_position', async () => {
  const { mv, frame } = await view();
  mv.showOverview(1900, 2960);
  assert.equal(mv.free, true); assert.equal(mv.freeBearing, 0);
  assert.equal(mv.freeCx, 1900); assert.equal(mv.freeCz, 2960);
  assert.ok(mv.toWorld(400, 300), 'the map can be pressed and panned without a position');
  mv.recentre();
  assert.equal(mv.free, true, 'nothing to recentre on without a position');
  frame();
  assert.equal(mv.free, true);
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = 0;
  frame();
  assert.equal(mv.free, false, 'follows the car');
  mv.hasFix = false; mv.free = false;
  mv.hasFix = true; mv.showOverview(5, 5);
  assert.equal(mv.free, false, 'no overview while there is a position');
});

test('Leaving_a_plan_preview_without_a_position_keeps_the_map', async () => {
  const { mv, frame } = await view();
  mv.showOverview(1900, 2960);
  mv.showPlan(-2000, 0, 0.05);
  mv.hidePlan();
  assert.equal(mv.planMode, false);
  assert.equal(mv.free, true, 'still showing the map');
  assert.equal(mv.freeBearing, 0, 'north up');
  assert.ok(!texts(frame()).includes('Waiting for the car position…'));
  mv.hasFix = true; frame();
  assert.equal(mv.free, false, 'follows the car once it has a position');
  mv.showPlan(0, 0, 0.05); mv.hidePlan();
  assert.equal(mv.free, false, 'with a position, back to following the car');
});

const sq = (kind, x, z, h) => ({ kind, xs: [Float32Array.of(x - h, x + h, x + h, x - h)], zs: [Float32Array.of(z - h, z - h, z + h, z + h)], x0: x - h, x1: x + h, z0: z - h, z1: z + h });
/** The calls from the last beginPath before call i up to i. */
const pathOf = (log, i) => { let b = i; while (b > 0 && log[b].op !== 'beginPath') b--; return log.slice(b, i + 1); };

test('Palettes_match_the_Windows_app', async () => {
  const { g } = await view();
  assert.deepEqual(JSON.parse(JSON.stringify(g.MAP_STYLES)), expect.palettes);
});

test('Areas_are_filled_per_kind_in_order_with_holes_in_the_same_path', async () => {
  const { g, mv, frame } = await view();
  const P = g.MAP_STYLES.osm;
  mv.userZoom = 1.5;
  mv.showOverview(1500, 1500);
  let log = frame();
  const forest = log.findIndex((c) => c.op === 'fill' && c.fill === P.forest);
  assert.ok(forest > 0, 'the forest is filled');
  assert.equal(log.filter((c) => c.op === 'fill' && c.fill === P.forest).length, 1, 'one fill for the kind');
  assert.ok(forest > 0 && [undefined, 'nonzero'].includes(log[forest].args[0]), 'nonzero fill');
  assert.equal(pathOf(log, forest).filter((c) => c.op === 'moveTo').length, 2, 'outer ring and hole in one path');

  g.map.areas = [sq(9, 0, 0, 20), sq(3, 100, 0, 40), sq(8, -100, 0, 40), sq(1, 0, 100, 40)];
  mv.showOverview(0, 0);
  log = frame();
  const order = log.filter((c) => c.op === 'fill' && [P.farmland, P.forest, P.water, P.building].includes(c.fill)).map((c) => c.fill);
  assert.deepEqual(order, [P.farmland, P.forest, P.water, P.building]);
  // a town's park and wood are drawn over its residential area
  g.map.areas = [sq(2, 0, 0, 30), sq(3, 100, 0, 30), sq(4, 50, 0, 200)];
  log = frame();
  const fills = log.filter((c) => c.op === 'fill' && [P.residential, P.grass, P.forest].includes(c.fill)).map((c) => c.fill);
  assert.deepEqual(fills, [P.residential, P.grass, P.forest]);
});

test('Style_switch_changes_background_roads_and_text_at_once', async () => {
  const { mv, frame } = await view();
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = 400;
  mv.style = 'dark';
  let log = frame();
  assert.equal(log.find((c) => c.op === 'fillRect').fill, '#222836');
  assert.ok(log.some((c) => c.op === 'stroke' && c.stroke === '#466080'), 'dark road colour');
  assert.equal(log.find((c) => c.op === 'fillText' && c.args[0] === ATTR).fill, '#dce2ec');
  mv.style = 'osm';
  log = frame();
  assert.equal(log.find((c) => c.op === 'fillRect').fill, '#f2efe9');
  assert.ok(log.some((c) => c.op === 'stroke' && c.stroke === '#ffffff'), 'light road colour');
  assert.equal(log.find((c) => c.op === 'fillText' && c.args[0] === ATTR).fill, '#282830');
  mv.style = 'x';
  assert.equal(frame().find((c) => c.op === 'fillRect').fill, '#f2efe9', 'unknown style reads as osm');
});

test('Tiny_shapes_are_skipped', async () => {
  const { g, mv, frame } = await view();
  mv.showOverview(-2950, -260);
  mv.userZoom = 2;
  assert.ok(frame().some((c) => c.op === 'fill' && c.fill === g.MAP_STYLES.osm.building), 'the house is drawn close up');
  mv.userZoom = 0.1;
  assert.ok(!frame().some((c) => c.op === 'fill' && c.fill === g.MAP_STYLES.osm.building), 'but not zoomed out');
});

test('Big_area_reaching_behind_the_camera_is_still_drawn_when_tilted', async () => {
  const { g, mv, frame } = await view();
  g.map.areas = [sq(3, 0, 0, 20000)];
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = 0; mv.bearing = 0;
  mv.speedKmh = 60; mv.tilt = mv.tiltMax;
  const log = frame();
  assert.ok(mv.tilt > 0.5, 'tilted');
  assert.ok(log.some((c) => c.op === 'fill' && c.fill === g.MAP_STYLES.osm.forest), 'the forest is filled');
});

test('clipBelow_cuts_at_the_near_edge', async () => {
  const { g } = await view();
  const xs = [-50, 50, 50, -50], ys = [-50, -50, 50, 50];
  let r = g.clipBelow(xs, ys, 0);
  assert.equal(r.xs.length, 4);
  assert.ok(r.ys.every((y) => y >= 0));
  assert.equal(r.ys.filter((y) => y === 0).length, 2);
  assert.equal(g.clipBelow(xs, ys, 60).xs.length, 0);
  r = g.clipBelow(xs, ys, -60);
  assert.deepEqual([...r.xs], xs); assert.deepEqual([...r.ys], ys);
});

test('Map_stays_tilted_while_following_the_car_at_any_speed', async () => {
  const { mv, frame } = await view();
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = 0; mv.bearing = 0;
  mv.speedKmh = 0; mv.tilt = mv.tiltMax;
  mv.lastT = performance.now() - 100; frame();
  assert.equal(mv.tilt, mv.tiltMax, 'stopped: still tilted');
  mv.tilt = 0; mv.lastT = performance.now() - 100; frame();
  assert.ok(mv.tilt > 0, 'stopped: tilts in from flat');
  mv.tilt = mv.tiltMax; mv.planMode = true; mv.lastT = performance.now() - 100; frame();
  assert.ok(mv.tilt < mv.tiltMax, 'planning a trip: back to flat');
  mv.planMode = false; mv.free = true; mv.tilt = mv.tiltMax; mv.lastT = performance.now() - 100; frame();
  assert.ok(mv.tilt < mv.tiltMax, 'looking around: back to flat');
});

test('Marked_roads_get_a_sign', async () => {
  const { mv, frame } = await view();
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = 0; mv.bearing = 0;
  mv.marks = [{ x: 0, z: -50, kind: 0 }, { x: 30, z: -50, kind: 1 }];
  const log = frame();
  assert.ok(log.some((c) => c.op === 'fill' && c.fill === 'rgb(211,47,47)'), 'red no-entry sign for a road not drivable in the game');
  assert.ok(log.some((c) => c.op === 'fill' && c.fill === 'rgb(255,160,0)'), 'amber sign for an avoided road');
});
