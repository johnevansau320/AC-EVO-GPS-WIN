import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { inflateSync, deflateSync } from 'node:zlib';
import path from 'node:path';
import { WEB, load, plain } from './load.mjs';

const FIX = path.join(WEB, 'test', 'fixture');
export const expect = JSON.parse(readFileSync(path.join(FIX, 'expect.json'), 'utf8'));
const bin = readFileSync(path.join(FIX, 'sample.acevomap.bin'));
const buf = (b) => b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength);

/** The fixture map read by mapdata.js (and the scripts it needs). */
export async function fixtureMap(extra = [], names = []) {
  const g = load(['units.js', 'mapdata.js', ...extra], ['MapData', ...names]);
  g.map = await g.MapData.load(buf(bin));
  return g;
}

test('Reads_the_fixture_like_the_csharp_reader', async () => {
  const { map: m } = await fixtureMap();
  const c = expect.counts;
  assert.deepEqual(plain(
    { nodes: m.nodeCount, edges: m.edgeCount, towns: m.cities.length, addresses: m.addresses.length, places: m.places.length, raceways: m.racewayX.length, pois: m.pois.length, roadLabels: m.roadLabels.length }),
    { nodes: c.nodes, edges: c.edges, towns: c.towns, addresses: c.addresses, places: c.places, raceways: c.raceways, pois: c.pois, roadLabels: c.roadLabels });
  assert.ok(expect.edges.length >= 5);
  for (const x of expect.edges) {
    const e = x.edge;
    assert.equal(m.eWayId[e], x.wayId, 'way id of edge ' + e);
    assert.deepEqual(plain([m.eFrom[e], m.eTo[e], m.eFlags[e], m.eGrade[e], m.eSpeed[e]]), [x.from, x.to, x.flags, x.grade, x.speed], 'edge ' + e);
    assert.equal(m.eName[e], x.name); assert.equal(m.eRef[e], x.ref);
    assert.equal(m.roadText(e), x.roadText); assert.equal(m.isSpeedTagged(e), x.speedTagged);
    assert.ok(Math.abs(m.eLen[e] - x.length) <= 0.01, `length of edge ${e}: ${m.eLen[e]} vs ${x.length}`);
  }
  assert.equal(m.nordschleife.name, expect.nordschleife);
  assert.equal(m.nordschleife.kind, 1);
  assert.equal(m.racewayX[0].length, m.racewayZ[0].length);
  assert.deepEqual(plain(m.addresses.map((a) => [a.street, a.number, a.town, a.postcode]).sort()), [['Hauptstraße', '3', 'Adenau', '53518'], ['Hauptstraße', '5', 'Adenau', '53518']]);
  assert.deepEqual(plain(m.pois.map((p) => p.type).sort()), [1, 1, 3]);
  assert.ok(m.frame.e0 > 300000 && m.frame.n0 > 5000000, 'UTM 32 origin');
  assert.deepEqual(plain(m.cities.map((t) => t.name)), ['Adenau', 'Döttinger Höhe', 'Nürburg']);
});

test('Rejects_other_versions', async () => {
  const raw = inflateSync(bin);
  raw.writeUInt16LE(10, 4);
  const { MapData } = load(['units.js', 'mapdata.js'], ['MapData']);
  await assert.rejects(MapData.load(buf(deflateSync(raw))), { message: 'This map file is version 10; this app reads version 11. Update the Windows app and reload.' });
});

test('Truncated_file_fails_with_a_message', async () => {
  const { MapData } = load(['units.js', 'mapdata.js'], ['MapData']);
  await assert.rejects(MapData.load(buf(bin.subarray(0, bin.length >> 1))), (e) => e instanceof Error || (e && typeof e.message === 'string'));
  const raw = inflateSync(bin);
  await assert.rejects(MapData.load(buf(deflateSync(raw.subarray(0, raw.length >> 1)))), (e) => e && /map file is damaged/.test(e.message));
});

test('Without_DecompressionStream_the_message_names_the_browser_versions', async () => {
  const { MapData } = load(['units.js', 'mapdata.js'], ['MapData'], { DecompressionStream: undefined });
  await assert.rejects(MapData.load(buf(bin)), { message: 'This browser cannot read the map. It needs Safari / iPadOS 16.4 or later, or a current Chrome, Edge or Firefox.' });
});
