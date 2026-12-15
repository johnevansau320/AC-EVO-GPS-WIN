'use strict';
/* The free-roam map (acevomap.bin from the Windows app): reader, spatial grid and lookups.
 * Units are metres in plan 2's map frame (x east, z south, origin at frame.e0/n0 in UTM zone 32). */

// AC EVO maps carry fuel stations and parking only (plan 2's POI kinds)
const POI = { FUEL: 1, PARKING: 3 };
const POI_LABEL = { 1: 'Fuel station', 3: 'Parking' };

function normalizeName(s) {
  return s.normalize('NFD').replace(/\p{Mn}+/gu, '').toLowerCase(); // as C# City.Normalize: non-spacing marks only
}

class MapData {
  /** Inflates acevomap.bin (zlib) and reads it. Rejects with a message a person can act on. */
  static async load(compressed) {
    if (typeof DecompressionStream === 'undefined') throw new Error('This browser cannot read the map. It needs Safari / iPadOS 16.4 or later, or a current Chrome, Edge or Firefox.');
    const raw = await new Response(new Blob([compressed]).stream().pipeThrough(new DecompressionStream('deflate'))).arrayBuffer();
    return MapData.parse(raw);
  }

  /** Reads the "ETSM" version 12 layout written by src/AcEvoGps.Map/File/MapFileWriter.cs (already inflated). */
  static parse(raw) {
    const u8 = new Uint8Array(raw);
    if (u8.length < 24 || String.fromCharCode(u8[0], u8[1], u8[2], u8[3]) !== 'ETSM') throw new Error('This is not an AC EVO GPS map file');
    const ver = new DataView(raw).getUint16(4, true);
    if (ver !== 12) throw new Error('This map file is version ' + ver + '; this app reads version 12. Update the Windows app and reload.');
    try { return MapData.read(raw); } catch (e) {
      if (e instanceof RangeError) throw new Error('The map file is damaged - reload the page, or install the map again in the Windows app');
      throw e;
    }
  }

  static read(raw) {
    const dv = new DataView(raw), u8 = new Uint8Array(raw);
    const dec = new TextDecoder('utf-8');
    let o = 8;
    const u32 = () => { const v = dv.getUint32(o, true); o += 4; return v; };
    const f32 = () => { const v = dv.getFloat32(o, true); o += 4; return v; };
    const str = () => { const n = u8[o]; if (o + 1 + n > u8.length) throw new RangeError('string'); const s = dec.decode(u8.subarray(o + 1, o + 1 + n)); o += 1 + n; return s; };
    const m = new MapData();
    m.ver = 11;
    m.minX = f32(); m.minZ = f32(); m.maxX = f32(); m.maxZ = f32();
    const nn = u32();
    m.nodeCount = nn; m.nodeX = new Float32Array(nn); m.nodeZ = new Float32Array(nn);
    for (let i = 0; i < nn; i++) { m.nodeX[i] = f32(); m.nodeZ[i] = f32(); }
    const jn = u32();
    m.roundabouts = new Set();
    for (let i = 0; i < jn; i++) { const jid = dv.getUint32(o, true); if (u8[o + 5] !== 0) m.roundabouts.add(jid); o += 6; }
    const en = u32();
    let total = 0;
    for (let i = 0, p = o; i < en; i++) { if (p + 17 > u8.length) throw new RangeError('edges'); const np = u8[p + 16]; total += np; p += 17 + 4 * np; }
    m.edgeCount = en;
    m.eFrom = new Int32Array(en); m.eTo = new Int32Array(en);
    m.eFlags = new Uint8Array(en); m.eCls = new Uint8Array(en); m.eGrade = new Uint8Array(en);
    m.eSpeed = new Uint16Array(en); m.eWidth = new Float32Array(en);
    m.eJid = new Uint32Array(en); m.ePtStart = new Int32Array(en + 1);
    m.ptX = new Float32Array(total); m.ptZ = new Float32Array(total); m.eLen = new Float32Array(en);
    let pp = 0;
    for (let i = 0; i < en; i++) {
      m.eFrom[i] = dv.getUint32(o, true); m.eTo[i] = dv.getUint32(o + 4, true);
      if (m.eFrom[i] >= nn || m.eTo[i] >= nn) throw new RangeError('edge node');
      const fl = u8[o + 8]; m.eFlags[i] = fl; m.eCls[i] = u8[o + 9];
      m.eGrade[i] = (fl >> 1) & 3;
      m.eSpeed[i] = u8[o + 10] * 5; m.eWidth[i] = u8[o + 11] / 4;
      m.eJid[i] = dv.getUint32(o + 12, true);
      const npts = u8[o + 16];
      o += 17;
      m.ePtStart[i] = pp;
      // points: int16 steps in quarter metres, the first from the start node
      let qx = Math.floor(m.nodeX[m.eFrom[i]] * 4 + 0.5), qz = Math.floor(m.nodeZ[m.eFrom[i]] * 4 + 0.5);
      let len = 0;
      for (let k = 0; k < npts; k++) {
        qx += dv.getInt16(o, true); qz += dv.getInt16(o + 2, true); o += 4;
        m.ptX[pp] = qx / 4; m.ptZ[pp] = qz / 4;
        if (k > 0) { const dx = m.ptX[pp] - m.ptX[pp - 1], dz = m.ptZ[pp] - m.ptZ[pp - 1]; len = Math.fround(len + Math.fround(Math.sqrt(Math.fround(Math.fround(dx * dx) + Math.fround(dz * dz))))); }
        pp++;
      }
      m.eLen[i] = Math.max(len, 0.5);
    }
    m.ePtStart[en] = pp;
    const cn = u32();
    m.cities = [];
    for (let i = 0; i < cn; i++) { const id = str(), name = str(); const x = f32(), z = f32(); m.cities.push({ id, name, x, z, key: normalizeName(name) }); }
    // as C# string.CompareOrdinal on the keys (UTF-16 code units)
    m.cities.sort((a, b) => (a.key < b.key ? -1 : a.key > b.key ? 1 : 0));
    if (u32() !== 0) throw new Error('This map file has companies: not an AC EVO map');
    const pn = u32();
    const filePois = [];
    for (let i = 0; i < pn; i++) { filePois.push({ type: u8[o], x: dv.getFloat32(o + 1, true), z: dv.getFloat32(o + 5, true) }); o += 9; }
    m.laneN = new Uint8Array(0); m.laneMask = new Uint16Array(0);
    const ln = u32(); o += 7 * ln;            // lanes: none in AC EVO maps
    const kn = u32(); for (let i = 0; i < kn; i++) { str(); str(); }   // company names: none
    m.roadLabels = [];
    const rn = u32();
    for (let i = 0; i < rn; i++) { const text = str(); m.roadLabels.push({ text, x: f32(), z: f32() }); }
    // background areas: per ring u8 kind (| 0x80 = a hole of the latest outer ring), u16 n, n x (f32 x, f32 z); ring 0 is the outer ring
    m.areas = [];
    const an = u32();
    let cur = null;
    for (let i = 0; i < an; i++) {
      const kb = u8[o], np = dv.getUint16(o + 1, true); o += 3;
      const xs = new Float32Array(np), zs = new Float32Array(np);
      for (let k = 0; k < np; k++) { xs[k] = f32(); zs[k] = f32(); }
      const kind = kb & 0x7f;
      if (kb & 0x80) { if (cur && cur.kind === kind) { cur.xs.push(xs); cur.zs.push(zs); } continue; }   // a hole without its outer ring is skipped
      cur = null;
      if (kind < 1 || kind > 9 || np < 3) continue;
      let x0 = Infinity, x1 = -Infinity, z0 = Infinity, z1 = -Infinity;
      for (let k = 0; k < np; k++) {
        const x = xs[k], z = zs[k];
        if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z;
      }
      cur = { kind, xs: [xs], zs: [zs], x0, x1, z0, z1 };
      m.areas.push(cur);
    }
    const bn = u32(); for (let i = 0; i < bn; i++) { o++; str(); o += 8; }   // borders: none
    const ccn = u32(); for (let i = 0; i < ccn; i++) { str(); str(); }      // the towns' country ("DE")
    const lc = u32();                                                     // lift: none
    for (let i = 0; i < lc; i++) { const e = u32(); o += m.ePtStart[e + 1] - m.ePtStart[e]; }
    m.ptLift = new Uint8Array(0); m.eHasLift = new Uint8Array(0);

    // ---- version 11: map frame, names, way ids, addresses, places, raceways
    m.frame = { e0: dv.getFloat64(o, true), n0: dv.getFloat64(o + 8, true) }; o += 16;
    m.frame.crs = str();
    const sn = u32();
    const strings = new Array(sn);
    for (let i = 0; i < sn; i++) strings[i] = str();
    const S = (i) => { if (i >= sn) throw new RangeError('string index'); return strings[i]; };
    const opt = (i) => (i === 0 ? null : S(i));
    m.eName = new Array(en); m.eRef = new Array(en);
    for (let e = 0; e < en; e++) { m.eName[e] = opt(u32()); m.eRef[e] = opt(u32()); }
    m.eWayId = new Float64Array(en);
    for (let e = 0; e < en; e++) { m.eWayId[e] = Number(dv.getBigInt64(o, true)); o += 8; }
    m.addresses = [];
    const adn = u32();
    for (let i = 0; i < adn; i++) {
      const street = S(u32()), number = str(), town = S(u32()), pc = u32();
      m.addresses.push({ street, number, town, postcode: pc === 0 ? null : S(pc), x: f32(), z: f32() });
    }
    m.places = [];
    const pln = u32();
    for (let i = 0; i < pln; i++) { const kind = u8[o]; o++; const name = str(); m.places.push({ kind, name, x: f32(), z: f32() }); }
    m.racewayX = []; m.racewayZ = [];
    const rwn = u32();
    for (let i = 0; i < rwn; i++) {
      const np = dv.getUint16(o, true); o += 2;
      const xs = new Float32Array(np), zs = new Float32Array(np);
      for (let k = 0; k < np; k++) { xs[k] = f32(); zs[k] = f32(); }
      m.racewayX.push(xs); m.racewayZ.push(zs);
    }
    // rivers (1) and streams (2)
    m.waterways = [];
    const wn = u32();
    for (let i = 0; i < wn; i++) {
      const kind = u8[o], np = dv.getUint16(o + 1, true); o += 3;
      const xs = new Float32Array(np), zs = new Float32Array(np);
      for (let k = 0; k < np; k++) { xs[k] = f32(); zs[k] = f32(); }
      if (kind === 1 || kind === 2) m.waterways.push({ kind, xs, zs });
    }
    // points of interest and the Nordschleife come from the places (kinds: 1 Nordschleife, 2 fuel, 3 parking, 4 named)
    m.pois = [];
    m.nordschleife = null;
    for (const p of m.places) {
      if (p.kind === 2) m.pois.push({ type: POI.FUEL, x: p.x, z: p.z });
      else if (p.kind === 3) m.pois.push({ type: POI.PARKING, x: p.x, z: p.z });
      else if (p.kind === 1 && !m.nordschleife) m.nordschleife = p;
    }
    if (!m.pois.length) m.pois = filePois;
    m.buildGrid();
    return m;
  }

  buildGrid() {
    this.cell = 400;
    this.cols = Math.floor((this.maxX - this.minX) / this.cell) + 2;
    this.rows = Math.floor((this.maxZ - this.minZ) / this.cell) + 2;
    const counts = new Int32Array(this.cols * this.rows + 1);
    const each = (f) => {
      for (let e = 0; e < this.edgeCount; e++) {
        let x0 = 1e30, x1 = -1e30, z0 = 1e30, z1 = -1e30;
        for (let p = this.ePtStart[e]; p < this.ePtStart[e + 1]; p++) {
          const x = this.ptX[p], z = this.ptZ[p];
          if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z;
        }
        if (x0 > x1) continue;
        const cx0 = this.cellX(x0), cx1 = this.cellX(x1), cz0 = this.cellZ(z0), cz1 = this.cellZ(z1);
        for (let cz = cz0; cz <= cz1; cz++) for (let cx = cx0; cx <= cx1; cx++) f(e, cz * this.cols + cx);
      }
    };
    each((e, c) => { counts[c + 1]++; });
    for (let i = 1; i < counts.length; i++) counts[i] += counts[i - 1];
    this.cellStart = counts;
    this.cellEdges = new Int32Array(counts[counts.length - 1]);
    const fill = new Int32Array(this.cols * this.rows);
    each((e, c) => { this.cellEdges[this.cellStart[c] + fill[c]] = e; fill[c]++; });
    this.stamp = new Int32Array(this.edgeCount);
    this.stampGen = 0;
  }

  cellX(x) { const v = Math.floor((x - this.minX) / this.cell); return v < 0 ? 0 : v > this.cols - 1 ? this.cols - 1 : v; }
  cellZ(z) { const v = Math.floor((z - this.minZ) / this.cell); return v < 0 ? 0 : v > this.rows - 1 ? this.rows - 1 : v; }

  /** Calls f(edge) once for every edge whose grid cells intersect the square [x±r, z±r]. */
  queryEdges(x, z, r, f) {
    const gen = ++this.stampGen;
    const cx0 = this.cellX(x - r), cx1 = this.cellX(x + r), cz0 = this.cellZ(z - r), cz1 = this.cellZ(z + r);
    for (let cz = cz0; cz <= cz1; cz++) for (let cx = cx0; cx <= cx1; cx++) {
      const c = cz * this.cols + cx;
      for (let k = this.cellStart[c]; k < this.cellStart[c + 1]; k++) {
        const e = this.cellEdges[k];
        if (this.stamp[e] !== gen) { this.stamp[e] = gen; f(e); }
      }
    }
  }

  isTwoWay(e) { return (this.eFlags[e] & 1) !== 0; }
  isHidden(e) { return (this.eFlags[e] & 16) !== 0; }
  /** True when OSM's maxspeed gave the speed (a sign is shown only then). */
  isSpeedTagged(e) { return (this.eFlags[e] & 32) !== 0; }
  /** The road as prompts and the map name it: its number, else its name (null for neither). */
  roadText(e) { return this.eRef[e] ?? this.eName[e]; }
  lanesAtEntry(e) { return e < this.laneN.length ? this.laneN[e] : 0; }
  laneMaskOf(e) { return e < this.laneMask.length ? this.laneMask[e] : 0; }

  deFrom(de) { return (de & 1) === 0 ? this.eFrom[de >> 1] : this.eTo[de >> 1]; }
  deTo(de) { return (de & 1) === 0 ? this.eTo[de >> 1] : this.eFrom[de >> 1]; }
  deCount(de) { const e = de >> 1; return this.ePtStart[e + 1] - this.ePtStart[e]; }
  deX(de, i) { const e = de >> 1; return (de & 1) === 0 ? this.ptX[this.ePtStart[e] + i] : this.ptX[this.ePtStart[e + 1] - 1 - i]; }
  deLift() { return 0; } // the free-roam map has no bridge heights
  deZ(de, i) { const e = de >> 1; return (de & 1) === 0 ? this.ptZ[this.ePtStart[e] + i] : this.ptZ[this.ePtStart[e + 1] - 1 - i]; }

  findCity(id) { id = id.toLowerCase(); return this.cities.find((c) => c.id.toLowerCase() === id) || null; }
}
