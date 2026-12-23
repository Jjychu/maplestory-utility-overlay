// Dynamic looks: they keep moving.
const gash = seed => { // one slash in its own units: length 1 along x, half width 1 across
  const r = rng(seed), side = (n, pow, wild) => { const out = [[-.5, 0]]; let u = -.5; while ((u += (.35 + r() * 1.3) / n) < .47) { const e = Math.sin(Math.PI * (u + .5) ** .85) ** pow * (1 - wild + r() * wild); out.push([u, e]); if (r() < .4) out.push([u + .012 + r() * .02, e * (1.25 + r() * .5)], [u + .02 + r() * .012, e * .8]); } out.push([.5, 0]); return out.sort((p, q) => p[0] - q[0]); }; // uneven, with torn barbs
  const shard = (mid, w, n, pow, wild, bend) => { const at = (u, v) => [u, mid + bend * (u * u * 4 - 1) + v * w]; return [...side(n, pow, wild).map(([u, e]) => at(u, -e)), ...side(n, pow, wild).reverse().map(([u, e]) => at(u, e))]; };
  const sliver = (u, v, l, z) => [[u - l / 2, v], [u - l * .1, v - z], [u + l / 2, v + (r() - .5) * .04], [u + l * .05, v + z * .8]], many = (n, f) => Array.from({ length: n }, f);
  return { mass: shard(0, .8, 15, .5, .45, .12), tongues: many(11, (_, i) => { const v = -.9 + i * .18, l = .3 + r() * .45 * (1.2 - Math.abs(v) * .6); return sliver(.28 + r() * .14, v, l, .05 + r() * .06); }), dark: many(13, () => sliver((r() - .5) * .6, (r() - .5) * 1.25, .18 + r() * .4, .025 + r() * .035)), pale: many(9, () => sliver((r() - .6) * .5, (r() - .5) * .8, .15 + r() * .4, .02 + r() * .03)), core: shard(.02, .3, 9, 1.1, .5, .1),
    arms: [-.7, -.22, .28, .74].map((v, i) => ({ v, len: [.78, 1.08, 1, .7][i], pts: shard(v, [.17, .23, .2, .14][i], 17, .75, .55, .1) })), shreds: many(16, () => { const u = r() - .5, v = (r() - .5) * 2, z = .02 + r() * .035; return [[u - z, v], [u + z * .3, v - z * (2 + r() * 4)], [u + z * 1.4, v + z], [u, v + z * 3]]; }), specks: many(22, () => [(r() - .5) * 1.25, (r() - .5) * 2.6, .3 + r(), r()]) };
};
const gashes = Array.from({ length: 6 }, (_, i) => gash(i * 19 + 7));
function chaosSlash(x, a, b, g, L, w, age, k, c) { // lands at once, a thick smear until about .3 s, scratches until about 1 s, black shreds after
  if (age < 0 || age > 1.45) return; const q = gashes[k % 6], hot = (al, l = .72) => c.hex === '#f0141e' ? `rgba(255,${Math.round(150 + l * 105)},${Math.round(40 + l * 150)},${al})` : c(al, l), put = (pts, col, sx = 1, sy = 1, mid = 0) => poly(x, pts.map(([u, v]) => [u * L * sx, (mid + (v - mid) * sy) * w]), col);
  x.save(); x.translate(a, b); x.rotate(g); if (k % 2) x.scale(1, -1); const reach = .35 + .65 * ease(age / .07), smear = 1 - soft(.16, .42, age), burn = soft(.45, 1.15, age);
  if (smear > 0) { x.save(); x.scale(reach, .75 + .25 * smear); x.globalAlpha = smear; const flash = age < .05;
    x.globalAlpha = smear * .9; x.fillStyle = c(1, -.94); x.beginPath(); x.moveTo(-L * .3, -w * .5); x.quadraticCurveTo(-L * .62, -w * .9, -L * .56, w * .5); x.quadraticCurveTo(-L * .47, w * .1, -L * .28, w * .55); x.fill(); // the dark hook behind the claw
    for (const f of q.tongues) put(f, flash ? hot(1, .6) : c(1, 0)); put(q.mass, flash ? hot(1, .55) : c(.96, -.12)); if (!flash) { for (const f of q.dark) put(f, c(.8, -.8)); for (const f of q.pale) put(f, hot(.9, .5)); } put(q.core, hot(1, .55 + .4 * smear), .45 + .3 * smear); x.restore(); }
  const arms = soft(.06, .25, age), fade = 1 - soft(.95, 1.45, age); if (arms > 0) { x.globalAlpha = arms * fade; for (const m of q.arms) { const thin = 1 - burn * .6; put(m.pts, c(.94, -.95), m.len, 1.25 * thin, m.v); if (burn < 1) put(m.pts, hot(1 - burn, .45), m.len * .965, .92 * thin, m.v); put(m.pts, c(1, -.04 - .55 * soft(.75, 1.4, age)), m.len * .95, .72 * thin * (1 - burn * .35), m.v); } }
  if (age > .12) { x.globalAlpha = Math.min(1, (age - .12) * 6) * fade * .9; const d = 1 + (age - .12) * .3; for (const f of q.shreds) put(f, c(1, -.95), d, d); }
  const fly = ease(age / .9); for (const [u, v, z, l] of q.specks) { x.globalAlpha = (1 - soft(.5, 1.3, age)) * .95; x.fillStyle = l > .6 ? hot(1, .8) : c(1, l > .3 ? 0 : -.5); const e = z * w * .055; x.fillRect(u * L * (.7 + .5 * fly), v * w * (.5 + .7 * fly), e * 1.6, e); }
  x.restore();
}
const chaosHits = [[120, 88, -.62], [1165, 640, -.55], [1168, 92, .6], [112, 636, .58], [250, 40, -.1], [1240, 505, 1.4], [1030, 684, .1], [38, 232, 1.66], [1010, 38, .12], [44, 480, 1.45], [262, 684, -.12], [1240, 235, 1.72]];
function chaosScreen(x, W, H, t, c) {
  const cyc = 2.4, now = t + .02; wash(x, W, H, c, .5 + .3 * Math.exp(-wrap(now, cyc) * 1.6)); // each round: twelve slashes, 0.09 s apart
  for (let n = Math.floor(now / cyc) - 1; n <= now / cyc; n++) { if (n < 0) continue; const r = rng(n * 31 + 8); chaosHits.forEach(([a, b, g], i) => { const j = r(), z = r(), y = r(); chaosSlash(x, a + (j - .5) * 36, b + (z - .5) * 16, g + (y - .5) * .16 + (i % 3 === 1 ? Math.PI : 0), 310 + z * 60, 46 + j * 10, now - n * cyc - i * .09, i + n, c); }); }
}
const rounds = (t, cyc, life, draw) => { const now = t + .02; for (let n = Math.max(0, Math.floor((now - life) / cyc)); n * cyc <= now; n++) draw(n, now - n * cyc, rng(n * 31 + 8)); };
const star5 = [[-.42, 0, .1], [.44, 0, .1], [-.05, 0, -.13], [.5, .02, -.02], [-.36, .02, 0], [1.5, -.02, -.04]]; // angle, then offset as a share of the length
function starScreen(x, W, H, t, c) { wash(x, W, H, c, .4 + .35 * Math.exp(-wrap(t, 3) * 1.6)); rounds(t, 3, 2.1, (n, now, r) => star5.forEach(([g, u, v], i) => chaosSlash(x, W * .5 + u * 640, H * .5 + v * 640, g + (r() - .5) * .14 + (i % 2 ? Math.PI : 0), i === 5 ? 540 : 660, 88, now - i * .12, i + n, c))); }
function rendScreen(x, W, H, t, c) { wash(x, W, H, c, .4 + .4 * Math.exp(-wrap(t, 1.9) * 1.8)); rounds(t, 1.9, 1.9, (n, now, r) => chaosSlash(x, W / 2 + (r() - .5) * 120, H / 2 + (r() - .5) * 60, (n % 2 ? 1 : -1) * (.44 + r() * .14) + (n % 4 > 1 ? Math.PI : 0), 1420, 215, now * .8, n + 1, c)); }
function raven(x, z, flap, col, rim) { // flies along +x
  const u = Math.sin(flap), wing = s => { x.beginPath(); x.moveTo(.3, -.02); x.quadraticCurveTo(.2 + s * .1, -.5 * u - .15, -.05 + s * .12, -1.02 * u - .06); x.lineTo(-.24 + s * .1, -.86 * u + .02); x.lineTo(-.3 + s * .1, -.72 * u - .02); x.lineTo(-.42 + s * .08, -.6 * u + .06); x.lineTo(-.4 + s * .06, -.4 * u); x.lineTo(-.48, -.24 * u + .08); x.lineTo(-.28, .06); x.closePath(); };
  x.save(); x.scale(z, z); x.lineJoin = 'round'; for (const [f, l] of [[rim, .09], [col, 0]]) { x.fillStyle = f; x.strokeStyle = f; x.lineWidth = l; for (const s of [1.6, 0]) { wing(s); x.fill(); if (l) x.stroke(); } x.beginPath(); x.moveTo(.86, .0); x.lineTo(.64, -.05); x.quadraticCurveTo(.5, -.17, .3, -.08); x.quadraticCurveTo(-.2, -.1, -.5, .02); x.lineTo(-.92, -.03); x.lineTo(-.84, .06); x.lineTo(-.94, .13); x.lineTo(-.45, .13); x.quadraticCurveTo(.1, .22, .5, .08); x.closePath(); x.fill(); if (l) x.stroke(); } x.restore();
}
function ravenScreen(x, W, H, t, c) {
  wash(x, W, H, c, .65); for (let i = 0; i < 22; i++) { const r = rng(i * 23 + 4), z = 17 + r() ** 2 * 34, sp = 120 + z * 4.2, a = wrap(r() * (W + 240) + t * sp, W + 240) - 120, b = 40 + r() * (H - 150) + Math.sin(t * 1.3 + i) * 20 - (a / W) * 40, k = .42 + .58 * soft(160, 470, Math.abs(a - W / 2)); x.save(); x.translate(a, b); x.rotate(-.1 + Math.cos(t * 1.3 + i) * .13); x.globalAlpha = k; raven(x, z, t * (8 + r() * 4) + i * 2, c(1, -.9), c(.8, .15)); x.restore(); }
  for (let i = 0; i < 16; i++) { const r = rng(i * 7 + 60), a = r() * W + Math.sin(t * 1.5 + i) * 26, b = wrap(r() * H + t * (34 + r() * 30), H + 40) - 20; x.save(); x.translate(a, b); x.rotate(Math.sin(t * 1.5 + i) + i); x.globalAlpha = .75 * clear(a, b, W, H, .4); feather(x, 17 + r() * 13, 4.5, c, -.8); x.restore(); }
}
function dustScreen(x, W, H, t, c) {
  wash(x, W, H, c, .5); for (let i = 0; i < 170; i++) { const r = rng(i * 13 + 5), a = wrap(r() * W + t * (12 + r() * 26) + Math.sin(t + i) * 10, W), b = wrap(r() * H + t * (16 + r() * 34), H), tw = Math.max(0, Math.sin(t * (2 + r() * 2.4) + r() * TAU)) ** 5, k = .38 + .62 * soft(130, 450, Math.abs(a - W / 2)); x.globalAlpha = k * (.35 + .65 * tw); if (tw > .12) star(x, a, b, (5 + r() * 15) * tw, c); else { x.fillStyle = c(.8, .6); x.beginPath(); x.arc(a, b, 1.6, 0, TAU); x.fill(); } } x.globalAlpha = 1;
}

const DYNAMICS = [
  { id: 'chaos', name: 'Chaos claws', hex: '#f0141e', draw: chaosScreen, s: 'Red-hot slashes tear round the edges.' },
  { id: 'rend', name: 'Chaos rend', hex: '#f0141e', draw: rendScreen, s: 'One giant claw swipe rips right across.' },
  { id: 'star', name: 'Chaos burst', hex: '#f0141e', draw: starScreen, s: 'Six slashes pile up in the middle, then burn out.' },
  { id: 'dust', name: 'Diamond dust', hex: '#a9e4ff', draw: dustScreen, s: 'Specks of ice drift by and catch the light.' },
  { id: 'raven', name: 'Raven flock', hex: '#a050ff', draw: ravenScreen, s: 'Black birds stream across and shed feathers.' },
];
