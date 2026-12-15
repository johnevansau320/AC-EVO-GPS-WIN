import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readdirSync } from 'node:fs';
import path from 'node:path';
import { WEB, read, load, indexScripts, memoryStorage } from './load.mjs';

test('All_scripts_load', () => {
  const scripts = indexScripts();
  assert.ok(scripts.includes('app.js'));
  load(scripts);
});

test('Index_references_only_existing_files', () => {
  const html = read('index.html');
  const refs = [...html.matchAll(/\b(?:src|href)="([^"#:]+)"/g)].map((x) => x[1]);
  const manifest = JSON.parse(read('manifest.webmanifest'));
  for (const r of [...refs, ...manifest.icons.map((i) => i.src)]) assert.ok(existsSync(path.join(WEB, r)), r + ' is missing');
});

test('No_truck_endpoints_or_texts', () => {
  const files = readdirSync(WEB).filter((f) => /\.(js|html)$/.test(f));
  for (const f of files) {
    const t = read(f);
    for (const bad of ['/gamegps', '/drops.json', '/lanes', '/cruise', 'assets.js', 'countries.js', 'Job Info', 'HEAVY', 'Sim ']) {
      assert.ok(!t.includes(bad), `${f} still contains "${bad}"`);
    }
    // "ferr" as in ferry / ferries: the bare substring would also hit "preferred" and "different"
    assert.ok(!/ferr(y|ies)/i.test(t), `${f} still mentions ferries`);
  }
});

test('Titles_say_ac_evo_gps', () => {
  const html = read('index.html');
  assert.match(html, /<title>AC EVO GPS<\/title>/);
  assert.match(html, /name="apple-mobile-web-app-title" content="AC EVO GPS"/);
  const m = JSON.parse(read('manifest.webmanifest'));
  assert.equal(m.name, 'AC EVO GPS');
  assert.equal(m.short_name, 'AC EVO GPS');
});

test('Storage_failures_do_not_throw', () => {
  const { ls } = load(indexScripts(), ['ls'], { localStorage: memoryStorage(true) });
  ls.set('x', 1);
  assert.equal(ls.get('x', 5), 1, 'kept for the session');
  assert.equal(ls.get('y', 5), 5);
});

test('Settings_are_kept_under_the_acevogps_prefix', () => {
  const store = memoryStorage();
  const { ls } = load(indexScripts(), ['ls'], { localStorage: store });
  ls.set('mode', 'SCENIC');
  assert.equal(store.getItem('acevogps.mode'), '"SCENIC"');
});

test('Top_bar_is_blue', () => {
  const html = read('index.html');
  for (const id of ['#banner', '#bThen']) {
    const rule = html.match(new RegExp(id + ' \\{[^}]*\\}'));
    assert.ok(rule, id + ' rule');
    assert.ok(rule[0].includes('background:rgba(17,48,150,.94)'), id + ' is #113096');
  }
});

test('Status_text_has_a_dark_back_in_both_map_styles', () => {
  const html = read('index.html');
  const rule = html.match(/#status \{[^}]*\}/)[0];
  assert.ok(rule.includes('background:rgba(20,24,32,.6)'), rule);
  assert.ok(/#status:empty \{[^}]*display:none/.test(html), 'no empty pill');
});
