'use strict';
/* Destination search: addresses, streets, towns, places and the Nordschleife, the way people type them (a port of
 * src/AcEvoGps.App/PlaceSearch.cs: same normalisation, scoring and ranking, so both apps list the same hits). */

const HOUSE_NUMBER = /^\d{1,4}[a-z]?$/;
const NORDSCHLEIFE_WORDS = ['nordschleife', 'ring', 'nurburgring', 'touristenfahrten'];
const HIT_RANK = { nordschleife: 0, town: 1, street: 3, place: 4 };

class PlaceSearch {
  /** Lower case, accents folded, ß as ss, ae/oe/ue as a/o/u. */
  static normalize(s) {
    return s.normalize('NFD').replace(/\p{Mn}+/gu, '').toLowerCase()
      .split('ß').join('ss').split('ae').join('a').split('oe').join('o').split('ue').join('u');
  }

  /** The words of a text, normalized; "Str." and "…str" become "strasse". */
  static words(text) {
    const out = [];
    for (const raw of PlaceSearch.normalize(text).split(/[ ,;\t]+/)) {
      if (!raw) continue;
      let w = raw;
      if (w.endsWith('str.') || w.endsWith('str')) w = w.slice(0, w.lastIndexOf('str')) + 'strasse';
      w = w.replace(/^\.+|\.+$/g, '');
      if (w) out.push(w);
    }
    return out;
  }

  constructor(map) {
    const W = PlaceSearch.words, N = PlaceSearch.normalize;
    const cand = (kind, title, subtitle, x, z, words, number = null, sortKey = '') => ({ hit: { kind, title, subtitle, x, z }, words, number, sortKey });
    this.nordschleife = null;
    const ns = map.nordschleife;
    if (ns) this.nordschleife = cand('nordschleife', 'Nordschleife', ns.name, ns.x, ns.z, [...new Set(W(ns.name).concat(NORDSCHLEIFE_WORDS))]);
    this.towns = map.cities.map((c) => cand('town', c.name, 'Town', c.x, c.z, W(c.name), null, N(c.name)));
    this.towns.sort((a, b) => (a.sortKey < b.sortKey ? -1 : a.sortKey > b.sortKey ? 1 : 0));
    this.others = [];
    for (const a of map.addresses) {
      const sub = !a.postcode ? a.town : (a.postcode + ' ' + a.town).trim();
      this.others.push(cand('address', a.street + ' ' + a.number, sub, a.x, a.z, W(a.street + ' ' + a.town + ' ' + (a.postcode || '')), N(a.number).split(' ').join('')));
    }
    for (const s of PlaceSearch.streets(map)) this.others.push(cand('street', s.name, s.town ? 'Street in ' + s.town : 'Street', s.x, s.z, W(s.name + ' ' + s.town)));
    for (const p of map.places) {
      if (p.kind === 1) continue;
      let sub = p.kind === 2 ? 'Fuel' : p.kind === 3 ? 'Parking' : 'Place';
      const near = PlaceSearch.nearestTown(map, p.x, p.z);
      if (near) sub += ' near ' + near;   // several "Aral" stations: say which one
      this.others.push(cand('place', p.name, sub, p.x, p.z, W(p.name)));
    }
  }

  /** Named roads, one per (name, nearest town), at the middle of the longest edge of that name there (in the order first met). */
  static streets(m) {
    const best = new Map();
    for (let e = 0; e < m.edgeCount; e++) {
      const name = m.eName[e];
      if (!name || !name.trim()) continue;
      const [mx, mz] = PlaceSearch.middle(m, e);
      const town = PlaceSearch.nearestTown(m, mx, mz), key = name + '\u0000' + town;
      const cur = best.get(key);
      if (!cur || m.eLen[e] > cur.len) best.set(key, { name, town, len: m.eLen[e], x: mx, z: mz });
    }
    return [...best.values()];
  }

  static nearestTown(m, x, z) {
    let town = '', bd = Infinity;
    for (const c of m.cities) {
      const d = (c.x - x) * (c.x - x) + (c.z - z) * (c.z - z);
      if (d < bd) { bd = d; town = c.name; }
    }
    return town;
  }

  static middle(m, e) {
    const f = Math.fround, half = f(m.eLen[e] / 2);
    let run = 0;
    for (let p = m.ePtStart[e] + 1; p < m.ePtStart[e + 1]; p++) {
      const dx = f(m.ptX[p] - m.ptX[p - 1]), dz = f(m.ptZ[p] - m.ptZ[p - 1]), d = f(Math.sqrt(f(f(dx * dx) + f(dz * dz))));
      if (f(run + d) >= half && d > 0) { const t = f(f(half - run) / d); return [f(m.ptX[p - 1] + f(t * dx)), f(m.ptZ[p - 1] + f(t * dz))]; }
      run = f(run + d);
    }
    return [m.ptX[m.ePtStart[e]], m.ptZ[m.ePtStart[e]]];
  }

  find(query, max = 30) {
    const tokens = PlaceSearch.words(query || '');
    const head = this.nordschleife ? [this.nordschleife] : [];
    if (!tokens.length) return head.concat(this.towns).slice(0, max).map((c) => c.hit);
    const ni = tokens.findIndex((t) => HOUSE_NUMBER.test(t));
    const number = ni >= 0 ? tokens[ni] : null;
    const words = tokens.filter((_, i) => i !== ni);
    const hits = [];
    for (const c of head.concat(this.towns, this.others)) {
      const kind = c.hit.kind;
      // an address: first when its number was typed, after its street otherwise
      const rank = kind === 'address' ? (number !== null ? 2 : 5) : HIT_RANK[kind];
      if (kind === 'address' && number !== null && c.number !== number) continue;
      if (!words.length && kind !== 'address') continue;   // a number alone finds only addresses
      let score = 0, all = true;
      for (const t of words) {
        let best = 0;
        for (const w of c.words) {
          if (w === t) { best = 3; break; }
          if (best === 0 && w.startsWith(t)) best = 1;
        }
        if (best === 0) { all = false; break; }
        score += best;
      }
      if (all) hits.push({ hit: c.hit, score, rank });
    }
    hits.sort((a, b) => b.score - a.score || a.rank - b.rank || a.hit.title.length - b.hit.title.length
      || (a.hit.title < b.hit.title ? -1 : a.hit.title > b.hit.title ? 1 : 0));
    return hits.slice(0, max).map((h) => h.hit);
  }
}
