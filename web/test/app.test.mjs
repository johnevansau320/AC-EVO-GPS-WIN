import { test } from 'node:test';
import assert from 'node:assert/strict';
import { load, indexScripts, run } from './load.mjs';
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
