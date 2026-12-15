'use strict';
/* Units for the screen and the voice: metric (the default) or imperial, the user's choice in Settings. Inputs are metric (metres, km, km/h). */

let unitChoice = (() => { try { const v = JSON.parse(localStorage.getItem('acevogps.units')); return v === 'imperial' ? v : 'metric'; } catch (e) { return 'metric'; } })();
const Units = {
  get choice() { return unitChoice; },
  set choice(v) { unitChoice = v === 'imperial' ? v : 'metric'; try { localStorage.setItem('acevogps.units', JSON.stringify(unitChoice)); } catch (e) { /* private mode */ } },
  get imperial() { return unitChoice === 'imperial'; },
  get speedUnit() { return Units.imperial ? 'mph' : 'km/h'; },
  get distUnit() { return Units.imperial ? 'mi' : 'km'; },
  speed(kmh) { return Units.imperial ? kmh / 1.609344 : kmh; },
  long(km) { return Units.imperial ? km / 1.609344 : km; },
  n(v, d = 0) { return Number(v).toLocaleString('en-US', { minimumFractionDigits: d, maximumFractionDigits: d }); },
  longText(km) { return Units.n(Units.long(km), km < 10 ? 1 : 0) + ' ' + Units.distUnit; },
  speedText(kmh) { return Math.round(Math.max(0, Units.speed(kmh))) + ' ' + Units.speedUnit; },
  // short distance for the screen, from metres
  short(m) {
    if (!Units.imperial) {
      if (m < 1000) return Math.max(10, Math.round(m / 10) * 10) + ' m';
      if (m < 10000) return (m / 1000).toFixed(1) + ' km';
      return Math.round(m / 1000) + ' km';
    }
    const mi = m / 1609.344;
    if (mi < 0.1) return Math.max(50, Math.round(m / 0.3048 / 50) * 50) + ' ft';
    if (mi < 10) return mi.toFixed(1) + ' mi';
    return Math.round(mi) + ' mi';
  },
  // distance as spoken, from metres
  spoken(m) {
    if (!Units.imperial) {
      if (m < 950) return Math.max(50, Math.round(m / 50) * 50) + ' meters';
      if (m < 10000) return Math.round(m / 500) / 2 + ' kilometers';
      return Math.round(m / 1000) + ' kilometers';
    }
    const mi = m / 1609.344;
    if (mi < 0.19) return Math.max(100, Math.round(m / 0.3048 / 100) * 100) + ' feet';
    if (mi < 0.38) return 'a quarter mile';
    if (mi < 0.63) return 'half a mile';
    if (mi < 0.88) return 'three quarters of a mile';
    if (mi < 1.25) return '1 mile';
    if (mi < 10) return Math.round(mi * 2) / 2 + ' miles';
    return Math.round(mi) + ' miles';
  },
};
