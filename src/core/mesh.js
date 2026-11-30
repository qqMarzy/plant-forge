// ============================================================================
//  Plant Forge · сборщик меша и геометрические примитивы
//
//  Вершина: позиция, нормаль, цвет (линейный RGB) и «гибкость»:
//    flex.x — рычаг изгиба на ветру (0 у корня, растёт к кончикам)
//    flex.y — трепет (листья, лепестки)
//    flex.z — номер части вида (для подсветки выбранной части в редакторе)
//  В Unity flex ляжет в UV2, ветер считается в шейдере — меш не пересобирается.
// ============================================================================
import { TAU, add, sub, mul, madd, dot, cross, vlen, norm, perp, rot } from './math.js';

export class MeshBuilder {
  constructor() {
    this.positions = []; this.normals = []; this.colors = []; this.flex = []; this.indices = [];
    this.part = 0;
    this.resetBounds();
  }
  clear() {
    this.positions.length = 0; this.normals.length = 0; this.colors.length = 0;
    this.flex.length = 0; this.indices.length = 0; this.part = 0;
    this.resetBounds();
  }
  resetBounds() { this.min = [Infinity, Infinity, Infinity]; this.max = [-Infinity, -Infinity, -Infinity]; }
  get vc() { return this.positions.length / 3; }
  get tris() { return this.indices.length / 3; }
  v(p, n, c, fb, ff) {
    this.positions.push(p[0], p[1], p[2]);
    this.normals.push(n[0], n[1], n[2]);
    this.colors.push(c[0], c[1], c[2]);
    this.flex.push(fb || 0, ff || 0, this.part);
    for (let i = 0; i < 3; i++) { if (p[i] < this.min[i]) this.min[i] = p[i]; if (p[i] > this.max[i]) this.max[i] = p[i]; }
    return this.vc - 1;
  }
  tri(a, b, c) { this.indices.push(a, b, c); }
}

// ---------- сечение с рёбрами (кактус) ----------
// множитель радиуса и его производная по углу; гребни в phase + 2πk/ribs
export function ribShape(th, ribs, depth, phase) {
  if (!ribs || depth <= 0) return [1, 0];
  const a = ribs * (th - phase);
  const f = Math.max(1e-3, 0.5 + 0.5 * Math.cos(a));
  const s = 1 - depth * (1 - Math.pow(f, 0.7));
  const ds = depth * 0.7 * Math.pow(f, -0.3) * (-0.5 * ribs * Math.sin(a));
  return [s, ds];
}

// ---------- трубка по кривой: стебли, ветки, черешки, тело кактуса ----------
// T: { cs, ts, ns, bs, rads, cols, fx } — точки кривой, касательные, рамки, радиусы, цвета, гибкость
// capH > 0 — закрыть конец куполом этой высоты
export function emitTube(B, T, segs, ribs, ribDepth, ribPhase, capH, capRings) {
  const { cs, ts, ns, bs, rads, cols, fx } = T;
  const K = cs.length, base = B.vc;
  const cosA = [], sinA = [], shp = [], dsh = [];
  for (let s = 0; s < segs; s++) {
    const a = s / segs * TAU;
    cosA.push(Math.cos(a)); sinA.push(Math.sin(a));
    const [sh, ds] = ribShape(a, ribs, ribDepth, ribPhase);
    shp.push(sh); dsh.push(ds);
  }
  const ringVerts = (c, n, b, r, col, f, nT, nScale) => {
    for (let s = 0; s < segs; s++) {
      const ca = cosA[s], sa = sinA[s];
      const er = [n[0] * ca + b[0] * sa, n[1] * ca + b[1] * sa, n[2] * ca + b[2] * sa];
      const et = [-n[0] * sa + b[0] * ca, -n[1] * sa + b[1] * ca, -n[2] * sa + b[2] * ca];
      let nr = norm([er[0] * shp[s] - et[0] * dsh[s], er[1] * shp[s] - et[1] * dsh[s], er[2] * shp[s] - et[2] * dsh[s]], er);
      if (nT) nr = norm(add(mul(nr, nScale), nT));
      B.v(madd(c, er, r * shp[s]), nr, col, f, 0);
    }
  };
  for (let j = 0; j < K; j++) ringVerts(cs[j], ns[j], bs[j], rads[j], cols[j], fx[j], null, 1);
  for (let j = 0; j < K - 1; j++) {
    for (let s = 0; s < segs; s++) {
      const a0 = base + j * segs + s, a1 = base + j * segs + (s + 1) % segs;
      B.tri(a0, a0 + segs, a1); B.tri(a1, a0 + segs, a1 + segs);
    }
  }
  if (capH > 0) {
    const L = K - 1, r = rads[L], t = ts[L];
    let prev = base + L * segs;
    for (let k = 1; k < capRings; k++) {
      const ph = k / capRings * Math.PI / 2, cp = Math.cos(ph), sp = Math.sin(ph);
      const start = B.vc;
      // нормаль эллипсоида: (cosφ / r, sinφ / h)
      const nx = cp / Math.max(r, 1e-6), ny = sp / Math.max(capH, 1e-6), nl = Math.hypot(nx, ny);
      ringVerts(madd(cs[L], t, capH * sp), ns[L], bs[L], r * cp, cols[L], fx[L], mul(t, ny / nl), nx / nl);
      for (let s = 0; s < segs; s++) {
        const a0 = prev + s, a1 = prev + (s + 1) % segs;
        B.tri(a0, start + s, a1); B.tri(a1, start + s, start + (s + 1) % segs);
      }
      prev = start;
    }
    const apex = B.v(madd(cs[L], t, capH), t, cols[L], fx[L], 0);
    for (let s = 0; s < segs; s++) B.tri(prev + s, apex, prev + (s + 1) % segs);
  }
}

// ---------- конус (иголка) ----------
export function emitCone(B, p, dir, len, r, segs, colBase, colTip, fb) {
  const n = perp(dir), b = cross(dir, n), base = B.vc;
  for (let s = 0; s < segs; s++) {
    const a = s / segs * TAU, er = add(mul(n, Math.cos(a)), mul(b, Math.sin(a)));
    B.v(madd(p, er, r), norm(add(er, mul(dir, r / Math.max(len, 1e-6)))), colBase, fb, 0);
  }
  const tip = B.v(madd(p, dir, len), dir, colTip, fb, 0);
  for (let s = 0; s < segs; s++) B.tri(base + s, tip, base + (s + 1) % segs);
}

// ---------- пластина: лист, лепесток, чашелистик ----------
// средняя жилка идёт от base по dir0, side0 — направление «вбок»;
// толщина o.thick > 0 даёт верх, низ и закрытое ребро; o.round → мясистый лист
function gridNormals(G, nu, cols, Ns, flip) {
  const out = new Array(G.length);
  for (let k = 0; k <= nu; k++) {
    for (let j = 0; j < cols; j++) {
      const du = sub(G[Math.min(k + 1, nu) * cols + j], G[Math.max(k - 1, 0) * cols + j]);
      const dv = sub(G[k * cols + Math.min(j + 1, cols - 1)], G[k * cols + Math.max(j - 1, 0)]);
      let n = cross(du, dv);
      const l = vlen(n);
      n = l > 1e-12 ? mul(n, 1 / l) : Ns[k];
      out[k * cols + j] = flip ? mul(n, -1) : n;
    }
  }
  return out;
}

export function emitBlade(B, base, dir0, side0, o) {
  const nu = o.nu, nv = o.nv, cols = 2 * nv + 1;
  const mids = new Array(nu + 1), tans = new Array(nu + 1), sides = new Array(nu + 1);
  let p = base, d = dir0, sd = side0;
  const step = o.len / nu, bp = o.bendPow || 1.5, den = Math.pow(nu, bp);
  for (let k = 0; k <= nu; k++) {
    mids[k] = p; tans[k] = d; sides[k] = sd;
    if (k < nu) {
      d = rot(d, sd, o.bend * (Math.pow(k + 1, bp) - Math.pow(k, bp)) / den);           // провисание
      if (o.lateral) { const N = norm(cross(d, sd)); const a = o.lateral / nu; d = rot(d, N, a); sd = rot(sd, N, a); }
      if (o.twist) sd = rot(sd, d, o.twist / nu);                                       // скрутка
      sd = norm(sub(sd, mul(d, dot(sd, d))), perp(d));
      p = madd(p, d, step);
    }
  }
  const n = (nu + 1) * cols, top = new Array(n), bot = o.thick ? new Array(n) : null, Ns = new Array(nu + 1);
  const asym = o.asym || 0, round = o.round || 0;
  for (let k = 0; k <= nu; k++) {
    const u = k / nu;
    const sh = Math.pow(Math.max(0, Math.sin(Math.PI * Math.pow(u, o.shapeA))), o.shapeB);
    const N = norm(cross(tans[k], sides[k]));
    Ns[k] = N;
    const w0 = o.wid * sh;
    const tk = o.thick ? o.thick * (round > 0 ? lerpN(Math.pow(1 - u, 0.7) * (0.35 + 0.65 * sh), Math.sqrt(sh), round) : Math.pow(1 - u, 0.7) * (0.35 + 0.65 * sh))
      + (o.baseThick || 0) * Math.pow(1 - u, 10) : 0;
    for (let j = 0; j < cols; j++) {
      const v = (j - nv) / nv, av = Math.abs(v);
      const w = w0 * (v < 0 ? 1 - asym : 1 + asym);
      const h = w0 * ((o.fold || 0) * av + (o.cup || 0) * v * v - (o.curl || 0) * Math.max(0, av - 0.45) * 1.8
        + (o.wave || 0) * av * av * Math.sin(u * (o.waveFreq || 0) + v * 2.0 + (o.wavePhase || 0)));
      const c = madd(madd(mids[k], sides[k], v * w), N, h);
      if (o.thick) {
        const edge = lerpN(1 - 0.55 * av * av, Math.sqrt(Math.max(0, 1 - 0.94 * av * av)), round);
        const rib = Math.pow(1 - av, 6) * (1 - round);
        top[k * cols + j] = madd(c, N, tk * 0.5 * edge * (1 - 0.5 * rib));      // сверху желобок по жилке
        bot[k * cols + j] = madd(c, N, -tk * edge * (0.5 + 1.1 * rib));         // снизу выпуклая жилка
      } else top[k * cols + j] = c;
    }
  }
  const fx = o.fx || (() => [0, 0]);
  const tn = gridNormals(top, nu, cols, Ns, false);
  const t0 = B.vc;
  for (let k = 0; k <= nu; k++) {
    const [fb, ff] = fx(k / nu);
    for (let j = 0; j < cols; j++) B.v(top[k * cols + j], tn[k * cols + j], o.color(k / nu, (j - nv) / nv, 0), fb, ff);
  }
  for (let k = 0; k < nu; k++) for (let j = 0; j < cols - 1; j++) {
    const a = t0 + k * cols + j; B.tri(a, a + cols, a + 1); B.tri(a + 1, a + cols, a + cols + 1);
  }
  if (!o.thick) return;
  const bn = gridNormals(bot, nu, cols, Ns, true);
  const b0 = B.vc;
  for (let k = 0; k <= nu; k++) {
    const [fb, ff] = fx(k / nu);
    for (let j = 0; j < cols; j++) B.v(bot[k * cols + j], bn[k * cols + j], o.color(k / nu, (j - nv) / nv, 1), fb, ff);
  }
  for (let k = 0; k < nu; k++) for (let j = 0; j < cols - 1; j++) {
    const a = b0 + k * cols + j; B.tri(a, a + 1, a + cols); B.tri(a + 1, a + cols + 1, a + cols);
  }
  // ребро: сшиваем верх и низ по краям
  for (const [edge, sgn] of [[0, -1], [cols - 1, 1]]) {
    const r0 = B.vc;
    for (let k = 0; k <= nu; k++) {
      const [fb, ff] = fx(k / nu);
      const i = k * cols + edge;
      const nrm = norm(add(mul(sides[k], sgn), mul(add(tn[i], bn[i]), 0.5 * round)), mul(sides[k], sgn));
      B.v(top[i], nrm, o.color(k / nu, sgn, 0), fb, ff);
      B.v(bot[i], nrm, o.color(k / nu, sgn, 1), fb, ff);
    }
    for (let k = 0; k < nu; k++) {
      const a = r0 + 2 * k; B.tri(a, a + 1, a + 2); B.tri(a + 2, a + 1, a + 3);
    }
  }
}
const lerpN = (a, b, t) => a + (b - a) * t;

// ---------- замкнутая по кругу сетка: плоды, цветоложе, серединка, семечко ----------
// rows колец по segs точек; centers — точка оси каждого кольца (для ориентации нормалей наружу);
// poleN — нормали для вырожденных колец (полюсов)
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
      else {
        n = mul(n, 1 / l);
        if (dot(n, sub(p, centers[r])) < 0) n = mul(n, -1);
      }
      B.v(p, n, colorFn(r, s), fb, ff);
    }
  }
  for (let r = 0; r < rows - 1; r++) {
    for (let s = 0; s < segs; s++) {
      const a0 = base + r * segs + s, a1 = base + r * segs + (s + 1) % segs;
      B.tri(a0, a1, a0 + segs); B.tri(a1, a1 + segs, a0 + segs);
    }
  }
}

// простое тело вращения по профилю [[радиус, высота], ...] вдоль оси A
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
  emitRevolve(B, G, rows, segs, centers, poleN, (r) => colorFn(r / Math.max(1, rows - 1)), () => [fb || 0, 0]);
}
