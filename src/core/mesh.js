// ============================================================================
//  Plant Forge · сборщик меша и геометрические примитивы (v2)
//
//  Главная идея оптимизации: мелкую форму рисует шейдер, а не полигоны.
//  У каждой вершины кроме позиции, нормали и цвета есть:
//    flex   (3) — x: рычаг изгиба на ветру, y: трепет, z: номер части (подсветка)
//    uv     (4) — x, y: координаты на поверхности, z: вид поверхности (KIND), w: случайное число органа
//    shape  (4) — параметры формы для шейдера (зависят от KIND)
//    shape2 (4) — ещё параметры / второй цвет
//  В Unity: uv → UV0, flex → UV1, shape → UV2, shape2 → UV3.
//  Индексы два списка: indices — обычная геометрия, indicesImp — плоды-импостеры
//  (им нужен шейдер, который пишет глубину; в Unity это второй сабмеш).
// ============================================================================
import { TAU, add, sub, mul, madd, dot, cross, vlen, norm, perp, rot, UP, clamp, smoothstep, frac } from './math.js';

// виды поверхностей
export const KIND = {
  SOLID: 0,   // обычная поверхность: стебли, плоды, цветоложе (кора, ареолы кактуса — в шейдере)
  BLADE: 1,   // лист / лепесток / чашелистик: контур, зубчики, лопасти, жилки — в шейдере
  SPRITE: 2,  // карточка, всегда смотрит в камеру: ягоды, колоски, облака листвы, дальние цветки
  RIBBON: 3,  // тонкий стебель лентой, повёрнутой к камере (дальние LOD, усики)
  CARD: 4,    // неподвижная карточка с рисунком шейдера: пучок колючек
  IMPOSTOR: 5, // плод-эллипсоид: 2 треугольника, шейдер находит пересечение луча с эллипсоидом
               // и пишет настоящую глубину — идеально круглый силуэт, доли, блеск, тени
};
// рисунки для SPRITE и CARD
export const SPR = { BERRY: 0, GRAIN: 1, STAR: 2, NEEDLE: 3, FOLIAGE: 4, FLOWER: 5 };
export const AXIAL = 16;   // прибавка к типу: карточка вращается только вокруг своей оси
export const DISK = 32;    // прибавка к типу: диск — к камере, но сплющен по наклону своей оси (цветок, пучок)
const Z4 = [0, 0, 0, 0];

export class MeshBuilder {
  constructor() {
    this.positions = []; this.normals = []; this.colors = []; this.flex = [];
    this.uvs = []; this.shapes = []; this.shapes2 = []; this.indices = []; this.indicesImp = [];
    this.part = 0; this.mat(KIND.SOLID);
    this.resetBounds();
  }
  clear() {
    for (const a of [this.positions, this.normals, this.colors, this.flex, this.uvs, this.shapes, this.shapes2, this.indices, this.indicesImp]) a.length = 0;
    this.part = 0; this.mat(KIND.SOLID);
    this.resetBounds();
  }
  resetBounds() { this.min = [Infinity, Infinity, Infinity]; this.max = [-Infinity, -Infinity, -Infinity]; }
  get vc() { return this.positions.length / 3; }
  get tris() { return (this.indices.length + this.indicesImp.length) / 3; }
  // материал для следующих вершин
  mat(kind, rnd = 0, sh = Z4, sh2 = Z4) { this.kind = kind; this.rnd = rnd; this.sh = sh; this.sh2 = sh2; }
  v(p, n, c, fb, ff, u, w) {
    this.positions.push(p[0], p[1], p[2]);
    this.normals.push(n[0], n[1], n[2]);
    this.colors.push(c[0], c[1], c[2]);
    this.flex.push(fb || 0, ff || 0, this.part);
    this.uvs.push(u || 0, w || 0, this.kind, this.rnd);
    const s = this.sh, s2 = this.sh2;
    this.shapes.push(s[0], s[1], s[2], s[3]);
    this.shapes2.push(s2[0], s2[1], s2[2], s2[3]);
    for (let i = 0; i < 3; i++) { if (p[i] < this.min[i]) this.min[i] = p[i]; if (p[i] > this.max[i]) this.max[i] = p[i]; }
    return this.vc - 1;
  }
  grow(p, r) {
    for (let i = 0; i < 3; i++) { this.min[i] = Math.min(this.min[i], p[i] - r); this.max[i] = Math.max(this.max[i], p[i] + r); }
  }
  tri(a, b, c) { this.indices.push(a, b, c); }
}

// ---------- сечение с рёбрами (кактус) ----------
export function ribShape(th, ribs, depth, phase) {
  if (!ribs || depth <= 0) return [1, 0];
  const a = ribs * (th - phase);
  const f = Math.max(1e-3, 0.5 + 0.5 * Math.cos(a));
  const s = 1 - depth * (1 - Math.pow(f, 0.7));
  const ds = depth * 0.7 * Math.pow(f, -0.3) * (-0.5 * ribs * Math.sin(a));
  return [s, ds];
}

// ---------- трубка: стебли, ветки, ствол, тело кактуса ----------
// T: { cs, ts, ns, bs, rads, cols, fx, arcs }; материал задаёт вызывающий (B.mat)
// UV: x — длина вдоль оси в метрах, y — доля окружности 0..1 (шов продублирован)
export function emitTube(B, T, segs, ribs, ribDepth, ribPhase, capH, capRings) {
  const { cs, ts, ns, bs, rads, cols, fx, arcs } = T;
  const K = cs.length, base = B.vc, row = segs + 1;
  const cosA = [], sinA = [], shp = [], dsh = [];
  for (let s = 0; s <= segs; s++) {
    const a = s / segs * TAU;
    cosA.push(Math.cos(a)); sinA.push(Math.sin(a));
    const [sh, ds] = ribShape(a, ribs, ribDepth, ribPhase);
    shp.push(sh); dsh.push(ds);
  }
  const ring = (c, n, b, r, col, f, u, nT, nScale) => {
    for (let s = 0; s <= segs; s++) {
      const ca = cosA[s], sa = sinA[s];
      const er = [n[0] * ca + b[0] * sa, n[1] * ca + b[1] * sa, n[2] * ca + b[2] * sa];
      const et = [-n[0] * sa + b[0] * ca, -n[1] * sa + b[1] * ca, -n[2] * sa + b[2] * ca];
      let nr = norm([er[0] * shp[s] - et[0] * dsh[s], er[1] * shp[s] - et[1] * dsh[s], er[2] * shp[s] - et[2] * dsh[s]], er);
      if (nT) nr = norm(add(mul(nr, nScale), nT));
      B.v(madd(c, er, r * shp[s]), nr, col, f, 0, u, s / segs);
    }
  };
  for (let j = 0; j < K; j++) ring(cs[j], ns[j], bs[j], rads[j], cols[j], fx[j], arcs ? arcs[j] : j, null, 1);
  for (let j = 0; j < K - 1; j++) {
    for (let s = 0; s < segs; s++) {
      const a0 = base + j * row + s;
      B.tri(a0, a0 + row, a0 + 1); B.tri(a0 + 1, a0 + row, a0 + row + 1);
    }
  }
  if (capH > 0 && capRings > 0) {
    const L = K - 1, r = rads[L], t = ts[L], u0 = arcs ? arcs[L] : L;
    let prev = base + L * row;
    for (let k = 1; k < capRings; k++) {
      const ph = k / capRings * Math.PI / 2, cp = Math.cos(ph), sp = Math.sin(ph);
      const start = B.vc;
      const nx = cp / Math.max(r, 1e-6), ny = sp / Math.max(capH, 1e-6), nl = Math.hypot(nx, ny);
      ring(madd(cs[L], t, capH * sp), ns[L], bs[L], r * cp, cols[L], fx[L], u0 + capH * sp, mul(t, ny / nl), nx / nl);
      for (let s = 0; s < segs; s++) { B.tri(prev + s, start + s, prev + s + 1); B.tri(prev + s + 1, start + s, start + s + 1); }
      prev = start;
    }
    const apex = B.v(madd(cs[L], t, capH), t, cols[L], fx[L], 0, u0 + capH, 0.5);
    for (let s = 0; s < segs; s++) B.tri(prev + s, apex, prev + s + 1);
  }
}

// ---------- контур пластины: тот же расчёт, что в шейдере ----------
// A — где шире всего, Bx — заострённость, teeth/lobes — «число + глубина» в одном числе
export function bladeOutline(u, A, Bx, teeth, lobes, heart) {
  if (u < 0 || u > 1) return 0;
  let s = Math.pow(Math.max(0, Math.sin(Math.PI * Math.pow(Math.max(u, 1e-4), A))), Bx);
  if (heart > 0) s = Math.max(s, heart * Math.sqrt(Math.max(0, Math.sin(Math.PI * Math.min(1, (u + 0.03) / 0.55)))) * (1 - smoothstep(0.2, 0.6, u)));
  const tN = Math.floor(teeth), tD = teeth - tN;
  if (tN > 0 && tD > 0) s *= 1 - tD * 0.6 * Math.pow(1 - frac(u * tN), 1.5) * smoothstep(0, 0.12, u) * smoothstep(1, 0.9, u);
  const lN = Math.floor(lobes), lD = lobes - lN;
  if (lN > 0 && lD > 0) s *= 1 - lD * (0.5 + 0.5 * Math.cos(TAU * u * lN)) * smoothstep(1, 0.82, u);
  return s;
}

// ---------- пластина: лист, лепесток, чашелистик ----------
// Геометрия — лента по контуру с небольшим запасом (rows × cols вершин),
// точный край, зубчики и жилки дорисует шейдер. o.sh/o.sh2 — параметры шейдера.
// Мясистый лист — две такие ленты (o.thick — толщина, o.under — нижняя):
// у середины они расходятся на толщину, к краю сходятся, а скруглённый край
// дорисовывает шейдер наклоном нормали. Контур всё равно точный — его режет шейдер.
export function emitBladeStrip(B, base, dir0, side0, o) {
  const nu = Math.max(1, o.rows), cols = o.cols;
  const mids = new Array(nu + 1), tans = new Array(nu + 1), sides = new Array(nu + 1);
  let p = base, d = dir0, sd = side0;
  const step = o.len / nu, bp = o.bendPow || 1.5, den = Math.pow(nu, bp);
  for (let k = 0; k <= nu; k++) {
    mids[k] = p; tans[k] = d; sides[k] = sd;
    if (k < nu) {
      d = rot(d, sd, o.bend * (Math.pow(k + 1, bp) - Math.pow(k, bp)) / den);
      if (o.lateral) { const N = norm(cross(d, sd)); const a = o.lateral / nu; d = rot(d, N, a); sd = rot(sd, N, a); }
      if (o.twist) sd = rot(sd, d, o.twist / nu);
      sd = norm(sub(sd, mul(d, dot(sd, d))), perp(d));
      p = madd(p, d, step);
    }
  }
  // ширина ленты в каждом ряду — максимум контура между соседними рядами (с запасом)
  const cover = new Array(nu + 1);
  for (let k = 0; k <= nu; k++) {
    let m = 0;
    for (let j = 0; j <= 8; j++) {
      const uu = (k - 1 + j / 4) / nu;
      if (uu >= 0 && uu <= 1) m = Math.max(m, bladeOutline(uu, o.sh[0], o.sh[1], o.sh[2], o.sh[3], o.sh2[2]));
    }
    cover[k] = o.full ? 1.02 : Math.min(1.25, m * 1.04 + 0.015);
  }
  const vs = cols === 2 ? [-1, 1] : cols === 5 ? [-1, -0.5, 0, 0.5, 1] : [-1, 0, 1];
  const C = vs.length, asym = o.asym || 0, wid = o.wid;
  const G = new Array((nu + 1) * C), Ns = new Array(nu + 1);
  const under = !!o.under, tsgn = under ? -1 : 1;
  for (let k = 0; k <= nu; k++) {
    const N = norm(cross(tans[k], sides[k]));
    Ns[k] = N;
    const sk = o.thick ? bladeOutline(k / nu, o.sh[0], o.sh[1], 0, 0, 0) : 0;
    for (let j = 0; j < C; j++) {
      const v = vs[j] * cover[k], av = Math.abs(v);
      const w = v * wid * (v < 0 ? 1 - asym : 1 + asym);
      let h = wid * ((o.fold || 0) * av + (o.cup || 0) * v * v - (o.curl || 0) * Math.max(0, av - 0.45) * 1.8
        + (o.wave || 0) * av * av * Math.sin(k / nu * (o.waveFreq || 0) + v * 2 + (o.wavePhase || 0)));
      if (o.thick) h += tsgn * 0.5 * o.thick * Math.sqrt(sk) * Math.sqrt(Math.max(0, 1 - (v / Math.max(sk, 1e-4)) ** 2));
      G[k * C + j] = madd(madd(mids[k], sides[k], w), N, h);
    }
  }
  B.mat(KIND.BLADE, o.rnd || 0, o.sh, o.sh2);
  const fx = o.fx || (() => [0, 0]);
  const b0 = B.vc;
  for (let k = 0; k <= nu; k++) {
    const [fb, ff] = fx(k / nu);
    for (let j = 0; j < C; j++) {
      const du = sub(G[Math.min(k + 1, nu) * C + j], G[Math.max(k - 1, 0) * C + j]);
      const dv = sub(G[k * C + Math.min(j + 1, C - 1)], G[k * C + Math.max(j - 1, 0)]);
      let n = cross(du, dv);
      const l = vlen(n);
      n = l > 1e-12 ? mul(n, tsgn / l) : mul(Ns[k], tsgn);
      const v = vs[j] * cover[k];
      B.v(G[k * C + j], n, o.color(k / nu, v, under), fb, ff, k / nu, v);
    }
  }
  for (let k = 0; k < nu; k++) for (let j = 0; j < C - 1; j++) {
    const a = b0 + k * C + j;
    if (under) { B.tri(a, a + 1, a + C); B.tri(a + 1, a + C + 1, a + C); }
    else { B.tri(a, a + C, a + 1); B.tri(a + 1, a + C, a + C + 1); }
  }
  return { mids, tans, sides, Ns };
}

// ---------- объёмная пластина (мясистые листья суккулентов) ----------
// контур — геометрией, верх и низ сшиты ребром; вид поверхности SOLID
function gridNormals(G, nu, cols, Ns, flip) {
  const out = new Array(G.length);
  for (let k = 0; k <= nu; k++) for (let j = 0; j < cols; j++) {
    const du = sub(G[Math.min(k + 1, nu) * cols + j], G[Math.max(k - 1, 0) * cols + j]);
    const dv = sub(G[k * cols + Math.min(j + 1, cols - 1)], G[k * cols + Math.max(j - 1, 0)]);
    let n = cross(du, dv);
    const l = vlen(n);
    n = l > 1e-12 ? mul(n, 1 / l) : Ns[k];
    out[k * cols + j] = flip ? mul(n, -1) : n;
  }
  return out;
}
export function emitFleshy(B, base, dir0, side0, o) {
  const nu = Math.max(1, o.rows), nv = Math.max(1, o.nv), cols = 2 * nv + 1;
  const mids = new Array(nu + 1), tans = new Array(nu + 1), sides = new Array(nu + 1);
  let p = base, d = dir0, sd = side0;
  const step = o.len / nu, bp = o.bendPow || 1.5, den = Math.pow(nu, bp);
  for (let k = 0; k <= nu; k++) {
    mids[k] = p; tans[k] = d; sides[k] = sd;
    if (k < nu) {
      d = rot(d, sd, o.bend * (Math.pow(k + 1, bp) - Math.pow(k, bp)) / den);
      if (o.twist) sd = rot(sd, d, o.twist / nu);
      sd = norm(sub(sd, mul(d, dot(sd, d))), perp(d));
      p = madd(p, d, step);
    }
  }
  const n = (nu + 1) * cols, top = new Array(n), bot = new Array(n), Ns = new Array(nu + 1);
  for (let k = 0; k <= nu; k++) {
    const u = k / nu;
    const sh = bladeOutline(u, o.A, o.Bx, 0, 0, 0);
    const N = norm(cross(tans[k], sides[k]));
    Ns[k] = N;
    const w0 = o.wid * sh, tk = o.thick * Math.sqrt(sh);
    for (let j = 0; j < cols; j++) {
      const v = (j - nv) / nv, av = Math.abs(v);
      const c = madd(madd(mids[k], sides[k], v * w0), N, w0 * (o.fold || 0) * av);
      const edge = Math.sqrt(Math.max(0, 1 - 0.94 * av * av));
      top[k * cols + j] = madd(c, N, tk * 0.5 * edge);
      bot[k * cols + j] = madd(c, N, -tk * 0.5 * edge);
    }
  }
  B.mat(KIND.SOLID, o.rnd || 0);
  const fx = o.fx || (() => [0, 0]);
  const tn = gridNormals(top, nu, cols, Ns, false), bn = gridNormals(bot, nu, cols, Ns, true);
  const t0 = B.vc;
  for (let k = 0; k <= nu; k++) { const [fb, ff] = fx(k / nu); for (let j = 0; j < cols; j++) B.v(top[k * cols + j], tn[k * cols + j], o.color(k / nu, (j - nv) / nv, 0), fb, ff, k / nu, 0); }
  for (let k = 0; k < nu; k++) for (let j = 0; j < cols - 1; j++) { const a = t0 + k * cols + j; B.tri(a, a + cols, a + 1); B.tri(a + 1, a + cols, a + cols + 1); }
  const b0 = B.vc;
  for (let k = 0; k <= nu; k++) { const [fb, ff] = fx(k / nu); for (let j = 0; j < cols; j++) B.v(bot[k * cols + j], bn[k * cols + j], o.color(k / nu, (j - nv) / nv, 1), fb, ff, k / nu, 0); }
  for (let k = 0; k < nu; k++) for (let j = 0; j < cols - 1; j++) { const a = b0 + k * cols + j; B.tri(a, a + 1, a + cols); B.tri(a + 1, a + cols + 1, a + cols); }
  for (const [edge, sgn] of [[0, -1], [cols - 1, 1]]) {
    const r0 = B.vc;
    for (let k = 0; k <= nu; k++) {
      const [fb, ff] = fx(k / nu), i = k * cols + edge;
      const nrm = norm(add(mul(sides[k], sgn), mul(add(tn[i], bn[i]), 0.5)), mul(sides[k], sgn));
      B.v(top[i], nrm, o.color(k / nu, sgn, 0), fb, ff, k / nu, 0);
      B.v(bot[i], nrm, o.color(k / nu, sgn, 1), fb, ff, k / nu, 0);
    }
    for (let k = 0; k < nu; k++) { const a = r0 + 2 * k; B.tri(a, a + 1, a + 2); B.tri(a + 2, a + 1, a + 3); }
  }
}

// ---------- замкнутая по кругу сетка: плоды, цветоложе, серединка ----------
export function emitRevolve(B, G, rows, segs, centers, poleN, colorFn, fxFn) {
  const base = B.vc;
  for (let r = 0; r < rows; r++) {
    const [fb, ff] = fxFn ? fxFn(r) : [0, 0];
    for (let s = 0; s < segs; s++) {
      const p = G[r * segs + s];
      const du = sub(G[Math.min(r + 1, rows - 1) * segs + s], G[Math.max(r - 1, 0) * segs + s]);
      const dv = sub(G[r * segs + (s + 1) % segs], G[r * segs + (s + segs - 1) % segs]);
      let n = cross(du, dv);
      const l = vlen(n);
      if (l < 1e-12 || vlen(dv) < 1e-9) n = poleN[r] || perp(du);
      else { n = mul(n, 1 / l); if (dot(n, sub(p, centers[r])) < 0) n = mul(n, -1); }
      B.v(p, n, colorFn(r, s), fb, ff, r / Math.max(1, rows - 1), s / segs);
    }
  }
  for (let r = 0; r < rows - 1; r++) for (let s = 0; s < segs; s++) {
    const a0 = base + r * segs + s, a1 = base + r * segs + (s + 1) % segs;
    B.tri(a0, a1, a0 + segs); B.tri(a1, a1 + segs, a0 + segs);
  }
}
export function emitLathe(B, origin, A, nR, bR, prof, segs, colorFn, fb) {
  const rows = prof.length, G = [], centers = [], poleN = [];
  for (let r = 0; r < rows; r++) {
    const c = madd(origin, A, prof[r][1]);
    centers.push(c);
    poleN.push(r === 0 ? mul(A, prof[1] && prof[1][1] < prof[0][1] ? 1 : -1) : mul(A, prof[r][1] >= prof[r - 1][1] ? 1 : -1));
    for (let s = 0; s < segs; s++) {
      const a = s / segs * TAU, ca = Math.cos(a), sa = Math.sin(a);
      G.push(madd(c, [nR[0] * ca + bR[0] * sa, nR[1] * ca + bR[1] * sa, nR[2] * ca + bR[2] * sa], prof[r][0]));
    }
  }
  emitRevolve(B, G, rows, segs, centers, poleN, r => colorFn(r / Math.max(1, rows - 1)), () => [fb || 0, 0]);
}

// ---------- карточка, повёрнутая к камере (2 треугольника) ----------
// axis — ось для «осевых» карточек (тип + AXIAL), иначе вверх; halfW/halfH — полуразмеры
export function emitSprite(B, center, axis, halfW, halfH, color, type, p1, color2, extra, rnd, fb, ff) {
  B.mat(KIND.SPRITE, rnd || 0, [halfW, type, halfH, p1 || 0], [color2[0], color2[1], color2[2], extra || 0]);
  const n = axis || UP, i0 = B.vc;
  B.v(center, n, color, fb, ff, -1, -1); B.v(center, n, color, fb, ff, 1, -1);
  B.v(center, n, color, fb, ff, 1, 1); B.v(center, n, color, fb, ff, -1, 1);
  B.tri(i0, i0 + 1, i0 + 2); B.tri(i0, i0 + 2, i0 + 3);
  B.grow(center, Math.max(halfW, halfH));
}
// ---------- неподвижная карточка с рисунком (пучок колючек) ----------
export function emitCard(B, center, normal, xAxis, halfW, halfH, color, type, p1, color2, extra, rnd, fb) {
  const yAxis = norm(cross(normal, xAxis));
  B.mat(KIND.CARD, rnd || 0, [halfW, type, halfH, p1 || 0], [color2[0], color2[1], color2[2], extra || 0]);
  const i0 = B.vc;
  for (const [x, y] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) {
    B.v(add(center, add(mul(xAxis, x * halfW), mul(yAxis, y * halfH))), normal, color, fb, 0, x, y);
  }
  B.tri(i0, i0 + 1, i0 + 2); B.tri(i0, i0 + 2, i0 + 3);
}
// ---------- лента вдоль кривой, повёрнутая к камере (тонкие стебли вдали) ----------
export function emitRibbon(B, cs, ts, rads, cols, fx, arcs, rnd) {
  const i0 = B.vc;
  for (let j = 0; j < cs.length; j++) {
    B.mat(KIND.RIBBON, rnd || 0, [rads[j], 0, 0, 0]);
    B.v(cs[j], ts[j], cols[j], fx[j], 0, arcs[j], -1);
    B.v(cs[j], ts[j], cols[j], fx[j], 0, arcs[j], 1);
    B.grow(cs[j], rads[j]);
  }
  for (let j = 0; j < cs.length - 1; j++) { const a = i0 + j * 2; B.tri(a, a + 2, a + 1); B.tri(a + 1, a + 2, a + 3); }
}

// ---------- плод-импостер: эллипсоид на одной карточке ----------
// center — центр, axis — ось (от плодоножки), R — радиус поперёк, H — полуось вдоль.
// col0 — цвет у плодоножки, col1 — на дальнем конце; lobes — «число + глубина» долей.
export function emitImpostor(B, center, axis, R, H, col0, col1, lobes, dent, gloss, rnd, fb, ff) {
  B.mat(KIND.IMPOSTOR, rnd || 0, [R, H, lobes || 0, Math.round(clamp(gloss, 0, 1) * 20) + Math.min(0.99, Math.max(0, dent || 0))],
    [col1[0], col1[1], col1[2], 0]);
  const i0 = B.vc;
  B.v(center, axis, col0, fb, ff, -1, -1); B.v(center, axis, col0, fb, ff, 1, -1);
  B.v(center, axis, col0, fb, ff, 1, 1); B.v(center, axis, col0, fb, ff, -1, 1);
  B.indicesImp.push(i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3);
  B.grow(center, Math.max(R, H));
}

// ---------- мясистый лист: замкнутая «линза» без дыр ----------
// Сечение — эллипс: ширина идёт точно по контуру листа, толщина — по профилю,
// края верха и низа смыкаются. Ряды гуще у кончика и основания (там контур
// поворачивает круче), нормали гладкие. o: rows, segs, len, wid, thick, A, Bx,
// bend, bendPow, twist, fold (крылья вверх), keel (киль снизу), color(u, v, under), fx, rnd.
export function emitLens(B, base, dir0, side0, o) {
  const nu = Math.max(3, o.rows), segs = Math.max(4, o.segs) & ~1;
  const NF = 24, fm = [], ft = [], fs = [];
  let p = base, d = dir0, sd = side0;
  const step = o.len / NF, bp = o.bendPow || 1.5, den = Math.pow(NF, bp);
  for (let k = 0; k <= NF; k++) {
    fm.push(p); ft.push(d); fs.push(sd);
    if (k < NF) {
      d = rot(d, sd, o.bend * (Math.pow(k + 1, bp) - Math.pow(k, bp)) / den);
      if (o.twist) sd = rot(sd, d, o.twist / NF);
      sd = norm(sub(sd, mul(d, dot(sd, d))), perp(d));
      p = madd(p, d, step);
    }
  }
  const lv = (a, b, t) => add(mul(a, 1 - t), mul(b, t));
  const R = nu + 1, G = new Array(R * segs), us = [], cs = [], under = [], tans = [];
  for (let k = 0; k <= nu; k++) {
    const u = 0.5 - 0.5 * Math.cos(Math.PI * k / nu);
    const x = u * NF, i = Math.min(NF - 1, Math.floor(x)), t = x - i;
    const m = lv(fm[i], fm[i + 1], t), tg = norm(lv(ft[i], ft[i + 1], t), ft[i]);
    let sv = norm(lv(fs[i], fs[i + 1], t), fs[i]);
    sv = norm(sub(sv, mul(tg, dot(sv, tg))), perp(tg));
    const N = norm(cross(tg, sv));
    const sh = bladeOutline(u, o.A, o.Bx, 0, 0, 0);
    const a = o.wid * sh, b = 0.5 * o.thick * Math.pow(sh, 0.75);
    us.push(u); tans.push(tg);
    for (let j = 0; j < segs; j++) {
      const ph = j / segs * TAU, c = Math.cos(ph), sn = Math.sin(ph);
      let y = b * sn + (o.fold || 0) * a * Math.abs(c) * 0.25;
      if (sn < 0) y -= (o.keel || 0) * b * (1 - Math.abs(c));          // киль снизу
      else y -= (o.channel || 0) * b * sn * (1 - Math.abs(c));          // желобок сверху
      G[k * segs + j] = add(madd(m, sv, a * c), mul(N, y));
      if (k === 0) { cs.push(c); under.push(sn < 0); }
    }
  }
  B.mat(KIND.SOLID, o.rnd || 0, [0, 0, o.gloss || 0, 0]);
  const fx = o.fx || (() => [0, 0]);
  const nrm = new Array(R * segs);
  for (let k = 1; k < nu; k++) for (let j = 0; j < segs; j++) {
    const du = sub(G[(k + 1) * segs + j], G[(k - 1) * segs + j]);
    const dp = sub(G[k * segs + (j + 1) % segs], G[k * segs + (j + segs - 1) % segs]);
    nrm[k * segs + j] = norm(cross(dp, du), tans[k]);
  }
  // на кончике и у основания сечение стягивается в точку: каждая вершина берёт нормаль своего столбца,
  // слегка повёрнутую вдоль листа, — иначе кончик выглядит гранёной пирамидкой
  for (let j = 0; j < segs; j++) {
    nrm[nu * segs + j] = norm(add(nrm[(nu - 1) * segs + j], mul(tans[nu], 0.7)));
    nrm[j] = norm(add(nrm[segs + j], mul(tans[0], -0.7)));
  }
  const b0 = B.vc;
  for (let k = 0; k <= nu; k++) {
    const [fb, ff] = fx(us[k]);
    for (let j = 0; j < segs; j++) B.v(G[k * segs + j], nrm[k * segs + j], o.color(us[k], cs[j], under[j]), fb, ff, us[k], cs[j]);
  }
  for (let k = 0; k < nu; k++) for (let j = 0; j < segs; j++) {
    const a = b0 + k * segs + j, b = b0 + (k + 1) * segs + j, c = b0 + k * segs + (j + 1) % segs, d = b0 + (k + 1) * segs + (j + 1) % segs;
    B.tri(a, c, b); B.tri(c, d, b);
  }
}
