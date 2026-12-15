import { test } from 'node:test';
import assert from 'node:assert/strict';
import { load, plain, indexScripts, run } from './load.mjs';
import { expect, bin, buf, fixtureMap } from './fixture.mjs';

test('Search_matches_the_windows_app', async () => {
  const g = await fixtureMap(['search.js'], ['PlaceSearch']);
  const s = new g.PlaceSearch(g.map);
  assert.ok(expect.search.length >= 20);
  for (const q of expect.search) {
    const hits = plain(s.find(q.query).slice(0, 5));
    assert.deepEqual(hits.map((h) => [h.kind, h.title, h.subtitle]), q.hits.map((h) => [h.kind, h.title, h.subtitle]), 'query ' + q.query);
    hits.forEach((h, i) => assert.ok(Math.abs(h.x - q.hits[i].x) <= 0.02 && Math.abs(h.z - q.hits[i].z) <= 0.02, `${q.query} hit ${i} position`));
  }
});

test('Empty_query_lists_the_nordschleife_first', async () => {
  const g = await fixtureMap(['search.js'], ['PlaceSearch']);
  const hits = plain(new g.PlaceSearch(g.map).find('  '));
  assert.deepEqual(hits.map((h) => h.title), ['Nordschleife', 'Adenau', 'Döttinger Höhe', 'Nürburg']);
  assert.equal(hits[0].kind, 'nordschleife');
});

/** The whole page with the fixture map in place of the download. */
async function page() {
  const g = load(indexScripts(), ['MapData']);
  g.__ctx.__m = await g.MapData.load(buf(bin));
  run(g, 'useMap(__m)');
  return g;
}

test('Search_list_escapes_names', async () => {
  const g = await page();
  const doc = g.__ctx.document;
  doc.htmlWrites.length = 0;
  run(g, "showSearch(false, '<b>')");
  const rows = doc.getElementById('modal').all().filter((e) => e.tagName === 'div' && e.textContent.includes('Ring'));
  assert.ok(rows.some((r) => r.textContent === 'Café <b>&"Ring"  —  Place near Nürburg'), 'listed as text: ' + rows.map((r) => r.textContent).join(' | '));
  assert.ok(!doc.htmlWrites.some((h) => h.includes('Ring')), 'no innerHTML with the name');
});

test('Nordschleife_button_routes_to_the_entry', async () => {
  const g = await page();
  const toasts = [];
  run(g, 'toast = (t) => __toasts.push(t)'.replace('__toasts', '__t'));
  g.__ctx.__t = toasts;
  run(g, "$('btnRing').onclick()");
  // no car position: the route waits for one, and the toast says why
  assert.deepEqual(toasts, ['AC EVO not running - start free roam (Trips > Plan a trip works without the game)']);
});
