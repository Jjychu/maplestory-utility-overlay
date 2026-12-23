// Shared drawing helpers. x is a canvas, c(alpha, light) the glow colour, s the cell size, m the margin round it.
const TAU = Math.PI * 2;
const clamp = (v, a = 0, b = 1) => Math.max(a, Math.min(b, v));
const ease = p => 1 - (1 - clamp(p)) ** 3;
const rng = seed => () => { seed = (seed + 0x6D2B79F5) | 0; let n = Math.imul(seed ^ (seed >>> 15), 1 | seed); n = (n + Math.imul(n ^ (n >>> 7), 61 | n)) ^ n; return ((n ^ (n >>> 14)) >>> 0) / 4294967296; };

function palette(hex) {
  const n = parseInt(hex.slice(1), 16), rgb = [n >> 16, (n >> 8) & 255, n & 255];
  const c = (a = 1, light = 0) => {
    const to = light < 0 ? 0 : 255, k = Math.abs(light);
    return `rgba(${rgb.map(v => Math.round(v + (to - v) * k)).join()},${a})`;
  };
  c.hex = hex;
  return c;
}

let quiet = false; // on while a dynamic look is drawn with a frame: the frame brings the edge tint, so it is not doubled
function wash(x, W, H, c, a, depth = 0.13) {
  if (quiet) return;
  const d = H * depth;
  for (const [x0, y0, x1, y1, r] of [
    [0, 0, 0, d, [0, 0, W, d]], [0, H, 0, H - d, [0, H - d, W, d]],
    [0, 0, d, 0, [0, 0, d, H]], [W, 0, W - d, 0, [W - d, 0, d, H]]]) {
    const g = x.createLinearGradient(x0, y0, x1, y1);
    g.addColorStop(0, c(a)); g.addColorStop(0.4, c(a * 0.3)); g.addColorStop(1, c(0));
    x.fillStyle = g; x.fillRect(...r);
  }
}
function ring(x, s, c, a, w = 0.07) {
  x.strokeStyle = c(a, 0.3); x.lineWidth = s * w; x.beginPath();
  x.roundRect(-s * w / 2, -s * w / 2, s * (1 + w), s * (1 + w), s * 0.12); x.stroke();
}
function halo(x, s, m, c, a) { // soft light outside the cell only
  x.save(); outside(x, s, m);
  x.shadowColor = c(1); x.shadowBlur = m * 1.1 * pixelScale(x); x.fillStyle = c(a);
  x.beginPath(); x.roundRect(-m * 0.12, -m * 0.12, s + m * 0.24, s + m * 0.24, s * 0.14); x.fill(); x.restore();
}
const pixelScale = x => x.getTransform().a;
function outside(x, s, m) { const p = new Path2D(); p.rect(-m, -m, s + 2 * m, s + 2 * m); p.roundRect(0, 0, s, s, s * 0.1); x.clip(p, 'evenodd'); }
function around(d, x0, y0, w, h) { // point and heading, d from 0 to 1 clockwise from the top left
  const p = 2 * (w + h); d = ((d % 1) + 1) % 1 * p;
  if (d < w) return [x0 + d, y0, 0]; d -= w;
  if (d < h) return [x0 + w, y0 + d, TAU / 4]; d -= h;
  if (d < w) return [x0 + w - d, y0 + h, TAU / 2]; d -= w;
  return [x0, y0 + h - d, -TAU / 4];
}
// Pictures that stop changing are drawn once and kept, as the app does.
const kept = new Map();
function still(key, x, w, h, ox, oy, draw) {
  const k = pixelScale(x), id = key + '|' + k.toFixed(3) + '|' + w;
  if (!kept.has(id)) {
    if (kept.size > 80) kept.clear();
    const cv = document.createElement('canvas'); cv.width = Math.ceil(w * k); cv.height = Math.ceil(h * k);
    const y = cv.getContext('2d'); y.scale(k, k); y.translate(-ox, -oy); draw(y); kept.set(id, cv);
  }
  x.drawImage(kept.get(id), ox, oy, w, h);
}

function petal(x, r, w) { x.beginPath(); x.moveTo(0, 0); x.bezierCurveTo(w, -r * .3, w * 1.05, -r * .82, w * .18, -r * .95); x.lineTo(0, -r * .88); x.lineTo(-w * .18, -r * .95); x.bezierCurveTo(-w * 1.05, -r * .82, -w, -r * .3, 0, 0); }
function settle(key, x, w, h, ox, oy, p, draw, c) { p < 1 ? draw(x, clamp(p)) : still(key + c.hex, x, w, h, ox, oy, y => draw(y, 1)); }
function blade(x, a, b, a2, b2, w, p, c) {
  if (p <= 0) return; const L = Math.hypot(a2 - a, b2 - b) * ease(p); x.save(); x.translate(a, b); x.rotate(Math.atan2(b2 - b, a2 - a));
  for (const [k, al, l] of [[1.9, .22, 0], [1, .95, .1], [.42, 1, .9]]) { x.fillStyle = c(al, l); x.beginPath(); x.moveTo(0, 0); x.quadraticCurveTo(L * .6, -w * k, L, 0); x.quadraticCurveTo(L * .6, w * k * .45, 0, 0); x.fill(); }
  x.restore();
}
function feather(x, l, w, c, light) { x.beginPath(); x.moveTo(0, 0); x.bezierCurveTo(-w, -l * .3, -w * .9, -l * .85, w * .15, -l); x.bezierCurveTo(w * .8, -l * .75, w * .75, -l * .25, 0, 0); x.fillStyle = c(.8, light); x.fill(); x.strokeStyle = c(.9, .75); x.lineWidth = w * .09; x.stroke(); x.beginPath(); x.moveTo(0, -l * .06); x.lineTo(w * .05, -l * .82); x.stroke(); }
function rounded(d, x0, y0, w, h, r) { // point and outward angle on a rounded box
  const A = w - 2 * r, B = h - 2 * r, q = r * TAU / 4; let v = (((d % 1) + 1) % 1) * (2 * (A + B) + 4 * q);
  for (const [len, cx, cy, tx, ty, g] of [[A, x0 + r, y0, 1, 0, -TAU / 4], [B, x0 + w, y0 + r, 0, 1, 0], [A, x0 + w - r, y0 + h, -1, 0, TAU / 4], [B, x0, y0 + h - r, 0, -1, TAU / 2]]) {
    if (v <= len) return [cx + tx * v, cy + ty * v, g]; v -= len;
    if (v <= q) { const a = g + v / r, ex = cx + tx * len - Math.cos(g) * r, ey = cy + ty * len - Math.sin(g) * r; return [ex + Math.cos(a) * r, ey + Math.sin(a) * r, a]; } v -= q;
  }
  return [x0 + r, y0, -TAU / 4];
}
const settleScreen = (key, x, W, H, p, draw, c) => settle(key, x, W, H, 0, 0, p, draw, c);
const settleIcon = (key, x, s, m, p, draw, c) => settle(key, x, s + 2 * m, s + 2 * m, -m, -m, p, draw, c);
const soft = (a, b, v) => { v = clamp((v - a) / (b - a)); return v * v * (3 - 2 * v); };
const edgeOf = (a, b, W, H) => Math.min(a, b, W - a, H - b);
const wrap = (v, n) => ((v % n) + n) % n;
const clear = (a, b, W, H, mid) => mid + (1 - mid) * (1 - soft(30, 190, edgeOf(a, b, W, H))); // fainter over the middle of the game
const taper = (y, pts, w0, w1, col) => { const n = pts.length - 1, L = [], R = []; pts.forEach((p, i) => { const q = pts[Math.min(n, i + 1)], o = pts[Math.max(0, i - 1)], g = Math.atan2(q[1] - o[1], q[0] - o[0]) + TAU / 4, w = (w0 + (w1 - w0) * i / n) / 2; L.push([p[0] + Math.cos(g) * w, p[1] + Math.sin(g) * w]); R.unshift([p[0] - Math.cos(g) * w, p[1] - Math.sin(g) * w]); }); y.fillStyle = col; y.beginPath(); [...L, ...R].forEach((p, i) => i ? y.lineTo(...p) : y.moveTo(...p)); y.closePath(); y.fill(); };
const burst = (t, rate, n, draw) => { for (let j = n - 1; j >= 0; j--) { const i = Math.floor(t * rate) - j; if (i >= 0) draw(i, t - i / rate, rng(i * 71 + 13)); } }; // the last n of a steady series: index, age, its own random numbers
const poly = (x, pts, fill) => { x.beginPath(); pts.forEach((p, i) => i ? x.lineTo(...p) : x.moveTo(...p)); x.closePath(); x.fillStyle = fill; x.fill(); };
const line = (x, pts) => { x.beginPath(); pts.forEach((p, i) => i ? x.lineTo(...p) : x.moveTo(...p)); x.stroke(); };
function star(x, a, b, r, c) { x.fillStyle = c(1, .85); x.beginPath(); for (let i = 0; i < 8; i++) { const q = i % 2 ? r * .24 : r, h = i * TAU / 8; x.lineTo(a + Math.sin(h) * q, b - Math.cos(h) * q); } x.fill(); }
function raven(x, z, flap, col, rim) { // flies along +x
  const u = Math.sin(flap), wing = s => { x.beginPath(); x.moveTo(.3, -.02); x.quadraticCurveTo(.2 + s * .1, -.5 * u - .15, -.05 + s * .12, -1.02 * u - .06); x.lineTo(-.24 + s * .1, -.86 * u + .02); x.lineTo(-.3 + s * .1, -.72 * u - .02); x.lineTo(-.42 + s * .08, -.6 * u + .06); x.lineTo(-.4 + s * .06, -.4 * u); x.lineTo(-.48, -.24 * u + .08); x.lineTo(-.28, .06); x.closePath(); };
  x.save(); x.scale(z, z); x.lineJoin = 'round'; for (const [f, l] of [[rim, .09], [col, 0]]) { x.fillStyle = f; x.strokeStyle = f; x.lineWidth = l; for (const s of [1.6, 0]) { wing(s); x.fill(); if (l) x.stroke(); } x.beginPath(); x.moveTo(.86, .0); x.lineTo(.64, -.05); x.quadraticCurveTo(.5, -.17, .3, -.08); x.quadraticCurveTo(-.2, -.1, -.5, .02); x.lineTo(-.92, -.03); x.lineTo(-.84, .06); x.lineTo(-.94, .13); x.lineTo(-.45, .13); x.quadraticCurveTo(.1, .22, .5, .08); x.closePath(); x.fill(); if (l) x.stroke(); } x.restore();
}
const rounds = (t, cyc, life, draw) => { const now = t + .02; for (let n = Math.max(0, Math.floor((now - life) / cyc)); n * cyc <= now; n++) draw(n, now - n * cyc, rng(n * 31 + 8)); };
