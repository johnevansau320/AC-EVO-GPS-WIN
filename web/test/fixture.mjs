// The fixture written by tests/AcEvoGps.App.Tests/WebFixtureTests.cs: the map, what the C# code makes of it, and a trip file.
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { WEB, load } from './load.mjs';

const FIX = path.join(WEB, 'test', 'fixture');
export const expect = JSON.parse(readFileSync(path.join(FIX, 'expect.json'), 'utf8'));
export const bin = readFileSync(path.join(FIX, 'sample.acevomap.bin'));
export const tripText = readFileSync(path.join(FIX, 'sample.acevotrip'), 'utf8');
export const buf = (b) => b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength);

/** The fixture map read by mapdata.js, in a context with `files` (after units.js and mapdata.js) and the globals `names`. */
export async function fixtureMap(files = [], names = [], globals = {}) {
  const g = load(['units.js', 'mapdata.js', ...files], ['MapData', ...names], globals);
  g.map = await g.MapData.load(buf(bin));
  return g;
}
