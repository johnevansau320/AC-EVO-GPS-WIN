import { test } from 'node:test';
import assert from 'node:assert/strict';
import { load, plain, indexScripts } from './load.mjs';
import { tripText } from './fixture.mjs';

const T = () => load(indexScripts(), ['parseTripFile', 'tripsToFileText', 'TRIP_FORMAT']);

test('Reads_the_windows_app_trip_file', () => {
  const g = T();
  assert.equal(g.TRIP_FORMAT, 'acevogps-trip');
  const r = plain(g.parseTripFile(tripText));
  assert.equal(r.error, null); assert.equal(r.skipped, 0);
  assert.deepEqual(r.trips.map((t) => [t.name, t.mode]), [['Adenau → Nordschleife', 'SCENIC'], ['To Döttinger Höhe', 'FASTEST']]);
  const [a, b] = r.trips;
  assert.deepEqual(a.start, { x: -2600, z: -100, name: 'Adenau' });
  assert.deepEqual(a.stops, [{ x: 1000, z: 0, name: 'Selected point' }, { x: 2000, z: -800, name: 'Nürburg' }]);
  assert.deepEqual(a.dest, { x: 1900, z: -2960, name: 'Nordschleife' });
  assert.equal(a.len, 6543);
  assert.equal(b.start, null); assert.deepEqual(b.stops, []);
  assert.deepEqual(b.dest, { x: 3200, z: -300, name: 'Döttinger Höhe' });
});

test('Written_file_round_trips', () => {
  const g = T();
  const trips = g.parseTripFile(tripText).trips;
  const text = g.tripsToFileText(trips);
  const back = plain(g.parseTripFile(text));
  assert.equal(back.error, null);
  assert.deepEqual(back.trips, plain(trips));
  const root = JSON.parse(text);
  assert.equal(root.format, 'acevogps-trip'); assert.equal(root.version, 1);
  assert.equal(root.note, 'AC EVO GPS trip file. Positions are map coordinates of the free-roam map.');
  assert.deepEqual(Object.keys(root.trips[0]), ['name', 'mode', 'start', 'stops', 'dest', 'lengthM']);
});

test('Trip_file_limits_and_rejections', () => {
  const g = T();
  const file = (trips, extra = {}) => JSON.stringify({ format: 'acevogps-trip', version: 1, trips, ...extra });
  const trip = (name) => ({ name, mode: 'FASTEST', dest: { x: 1, z: 2, name: 'D' } });
  assert.equal(g.parseTripFile('x'.repeat(1000001)).error, 'That file is too big to be a trip file');
  assert.equal(g.parseTripFile(JSON.stringify({ format: 'ets2gps-trip', version: 1, trips: [trip('a')] })).error, 'This is not an AC EVO GPS trip file');
  assert.equal(g.parseTripFile('not json').error, 'This is not an AC EVO GPS trip file');
  assert.equal(g.parseTripFile(file([trip('a')], { version: 2 })).error, 'This trip file is from a newer version of AC EVO GPS - update the app');
  const many = g.parseTripFile(file(Array.from({ length: 201 }, (_, i) => trip('t' + i))));
  assert.equal(many.trips.length, 200); assert.equal(many.skipped, 1);
  assert.equal(g.parseTripFile(file([trip('n'.repeat(120))])).trips[0].name.length, 80);
  const html = '<img src=x onerror=alert(1)>';
  assert.equal(g.parseTripFile(file([trip(html)])).trips[0].name, html, 'kept as text');
  assert.equal(g.parseTripFile(file([{ ...trip('a'), mode: 'HEAVY' }])).trips[0].mode, 'FASTEST');
});
