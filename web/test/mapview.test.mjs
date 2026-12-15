import { test } from 'node:test';
import assert from 'node:assert/strict';
import { fixtureMap } from './fixture.mjs';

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
  const g = await fixtureMap(['gfx.js', 'poiicons.js', 'mapview.js'], ['MapView'], { Path2D });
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
  mv.hasFix = true; mv.truckX = 0; mv.truckZ = -3000;
  const log = frame().filter((c) => c.op === 'stroke');
  const race = log.findIndex((c) => c.stroke === 'rgb(200,30,36)');
  const dash = log.findIndex((c, i) => i > race && c.stroke === '#fff');
  const road = log.findIndex((c) => c.stroke === 'rgb(26,32,44)');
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
