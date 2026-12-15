// Loads the web app's classic scripts into one vm context, the way a browser shares their globals, with a small fake browser around them.
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
import vm from 'node:vm';

export const WEB = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
export const read = (name) => readFileSync(path.join(WEB, name), 'utf8');

/** Anything: every property is another stub, calls and `new` give stubs, numbers read as 0. */
export function stub() {
  const store = {};
  const f = function () { return stub(); };
  return new Proxy(f, {
    get(t, k) {
      if (k === Symbol.toPrimitive) return () => 0;
      if (k === 'then') return undefined;
      if (k === Symbol.iterator) return function* () {};
      if (k === 'length') return 0;
      if (k in store) return store[k];
      return (store[k] = stub());
    },
    set(t, k, v) { store[k] = v; return true; },
    apply() { return stub(); },
    construct() { return stub(); },
  });
}

/** localStorage over a Map; `broken` makes every call throw, as private browsing can. */
export function memoryStorage(broken = false) {
  const m = new Map();
  const no = () => { throw new Error('storage disabled'); };
  return broken ? { getItem: no, setItem: no, removeItem: no } : {
    getItem: (k) => (m.has(k) ? m.get(k) : null), setItem: (k, v) => m.set(k, String(v)), removeItem: (k) => m.delete(k), map: m,
  };
}

/** The ids index.html declares. */
export function htmlIds() {
  return new Set([...read('index.html').matchAll(/\bid="([^"]+)"/g)].map((x) => x[1]));
}

/** A document whose getElementById knows only the ids of index.html (null otherwise, as in a browser). */
export function stubDocument(ids = htmlIds()) {
  const els = new Map();
  const doc = stub();
  doc.getElementById = (id) => (ids.has(id) ? (els.get(id) || (els.set(id, stub()), els.get(id))) : null);
  doc.createElement = () => stub();
  doc.querySelector = () => stub();
  doc.querySelectorAll = () => [];
  doc.elements = els;
  return doc;
}

/** Turns values made inside the context (its own Array and Object) into plain ones, for deepEqual. */
export const plain = (v) => JSON.parse(JSON.stringify(v));

/**
 * Runs `files` (names in web/) in order in one context and returns the globals named in `names`.
 * `globals` overrides or adds globals (fetch, localStorage, document, DecompressionStream, ...).
 */
export function load(files, names = [], globals = {}) {
  const ctx = {
    console, TextDecoder, TextEncoder, DecompressionStream, Response, Blob, URL, AbortController, performance, structuredClone,
    // the context has its own Math, Array, DataView, errors ...: only host objects come from outside
    setTimeout: () => 0, clearTimeout: () => {}, setInterval: () => 0, clearInterval: () => {},
    requestAnimationFrame: () => 0, cancelAnimationFrame: () => {},
    fetch: () => new Promise(() => {}),
    localStorage: memoryStorage(), document: stubDocument(), navigator: stub(), location: { protocol: 'http:', host: 'pc:31388', href: 'http://pc:31388/' },
    devicePixelRatio: 1, innerWidth: 1280, innerHeight: 800, matchMedia: () => ({ matches: false, addEventListener() {} }),
    addEventListener() {}, removeEventListener() {}, getComputedStyle: () => stub(), alert() {}, confirm: () => false,
    ...globals,
  };
  for (const k of Object.keys(globals)) if (globals[k] === undefined) delete ctx[k];
  ctx.window = ctx; ctx.self = ctx; ctx.globalThis = ctx;
  vm.createContext(ctx);
  for (const f of files) new vm.Script(read(f), { filename: f }).runInContext(ctx);
  const out = names.length ? new vm.Script('({' + names.join(',') + '})').runInContext(ctx) : {};
  out.__ctx = ctx;
  return out;
}

/** The scripts index.html loads, in order. */
export function indexScripts() {
  return [...read('index.html').matchAll(/<script src="([^"]+)"><\/script>/g)].map((x) => x[1]);
}
