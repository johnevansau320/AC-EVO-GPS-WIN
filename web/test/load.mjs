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

/**
 * A small fake DOM: elements keep their children, textContent and listeners, and every innerHTML write is recorded in
 * document.htmlWrites (tests check that names from map data or files never get there). Anything else on an element is a stub.
 */
export function fakeDocument(ids = htmlIds()) {
  const doc = { htmlWrites: [] };
  class El {
    constructor(tag, id) { this.tagName = tag; this.id = id || ''; this.children = []; this._text = ''; this.style = {}; this.listeners = {}; this.className = ''; this.value = ''; }
    get textContent() { return this._text + this.children.map((c) => c.textContent).join(''); }
    set textContent(v) { this._text = String(v); this.children = []; }
    get innerHTML() { return this._html || ''; }
    set innerHTML(v) { doc.htmlWrites.push(String(v)); this._html = String(v); this.children = []; this._text = ''; }
    appendChild(c) { this.children.push(c); c.parentNode = this; return c; }
    insertBefore(c) { return this.appendChild(c); }
    remove() { if (this.parentNode) this.parentNode.children = this.parentNode.children.filter((x) => x !== this); }
    addEventListener(type, fn) { (this.listeners[type] = this.listeners[type] || []).push(fn); }
    removeEventListener() {}
    dispatch(type, ev = {}) { for (const fn of this.listeners[type] || []) fn(ev); if (this['on' + type]) this['on' + type](ev); }
    querySelector() { return null; }
    querySelectorAll() { return []; }
    matches() { return false; }
    focus() {} select() {} click() {}
    getContext() { return stub(); }
    getBoundingClientRect() { return { left: 0, top: 0, width: 0, height: 0 }; }
    get classList() { return { add() {}, remove() {}, toggle() {}, contains: () => false }; }
    /** Every element below this one (depth first). */
    all() { return this.children.flatMap((c) => [c, ...c.all()]); }
  }
  const wrap = (el) => new Proxy(el, { get(t, k, r) { if (k in t || typeof k === 'symbol') return Reflect.get(t, k, r); if (k === 'then') return undefined; return (t[k] = stub()); } });
  const els = new Map();
  doc.getElementById = (id) => (ids.has(id) ? (els.get(id) || (els.set(id, wrap(new El('div', id))), els.get(id))) : null);
  doc.createElement = (tag) => wrap(new El(tag));
  doc.querySelector = () => null;
  doc.querySelectorAll = () => [];
  doc.addEventListener = () => {};
  doc.body = wrap(new El('body'));
  doc.elements = els;
  return doc;
}
/** Kept for older tests: the fake DOM. */
export const stubDocument = fakeDocument;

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
    localStorage: memoryStorage(), document: fakeDocument(), navigator: stub(), location: { protocol: 'http:', host: 'pc:31388', href: 'http://pc:31388/' },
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

/** Runs code in a context made by load() (top-level let/const of the scripts are in scope there). */
export function run(g, code) { return new vm.Script(code).runInContext(g.__ctx); }
