// Pictograms for the map's points of interest, drawn white on a coloured badge.
// Each icon is an SVG path on a 24 x 24 grid, filled with the even-odd rule. The same paths are used by the Windows and Android apps.
const POI_ICONS = {
  // fuel pump
  1: 'M5 3h9a1 1 0 0 1 1 1v17h1v1H4v-1h1z M7 5v5h6V5z M15 9h1.5a2 2 0 0 1 2 2v5a.5 .5 0 0 0 1 0v-6l-2-2 1-1 3 3v6a2.5 2.5 0 0 1-5 0v-5H15z',
  // parking: the parking sign
  3: 'M7 3h6.5a5 5 0 0 1 0 10H11v8H7z M11 7v2.5h2.5a1.25 1.25 0 0 0 0-2.5z',
};
const POI_COLORS = { 1: '#32cd32', 3: '#286edc' };
const POI_PATHS = {};
for (const k in POI_ICONS) { try { POI_PATHS[k] = new Path2D(POI_ICONS[k]); } catch (e) { /* no Path2D: letters fall back */ } }

// Draws the badge for a point of interest centred on (x, y); r is half the badge size in pixels.
function drawPoiIcon(g, type, x, y, r) {
  const p = POI_PATHS[type];
  g.save();
  g.translate(x, y);
  g.shadowColor = 'rgba(0,0,0,0.45)'; g.shadowBlur = r * 0.35; g.shadowOffsetY = r * 0.12;
  g.fillStyle = POI_COLORS[type] || '#808080';
  g.beginPath();
  if (g.roundRect) g.roundRect(-r, -r, 2 * r, 2 * r, r * 0.42); else g.rect(-r, -r, 2 * r, 2 * r);
  g.fill();
  g.shadowColor = 'transparent';
  g.lineWidth = Math.max(1.5, r * 0.1); g.strokeStyle = 'rgba(255,255,255,0.92)';
  g.stroke();
  if (p) {
    const s = (2 * r * 0.66) / 24;
    g.scale(s, s); g.translate(-12, -12);
    g.fillStyle = '#fff';
    g.fill(p, 'evenodd');
  }
  g.restore();
}
