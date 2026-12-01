// ============================================================================
//  Plant Forge · сборка геометрии под возраст растения (v2 — «умная» детализация)
//
//  buildMesh(inst, ageDays, { lod, size, detail }) → MeshBuilder
//
//  Детализация задаётся не таблицей «сколько рёбер у листа», а в ПИКСЕЛЯХ.
//  Для каждого уровня известно, сколько пикселей экрана занимает растение
//  (LODS[i].px). Отсюда у каждого органа — его размер на экране, и по нему:
//    • сколько граней у трубки и колец вдоль неё (ошибка силуэта < err пикселя);
//    • сколько рядов у листа (по изгибу), нужна ли толщина;
//    • ЧЕМ рисовать: геометрией, карточкой к камере, лентой, облаком листвы
//      или вовсе шейдером родителя (ареолы на кактусе вдали).
//  Мелкую форму (контур, зубчики, жилки, кору, рёбра вдали, зёрна в колоске)
//  рисует шейдер — она не стоит ни одного полигона.
//
//  Каждый орган по-прежнему появляется строго с нуля и растёт плавно.
// ============================================================================
import {
  UP, DOWN, TAU, add, sub, mul, madd, dot, cross, vlen, norm, perp, rot, turnToward, turnBy, azDir, hermite,
  mixC, scaleC, clamp, clamp01, smooth, lerp, grow, evalCurve, srgbToLinear, hexToRgb, angleBetween, hashStr,
} from './math.js';
import {
  MeshBuilder, KIND, SPR, AXIAL, DISK, ribShape, emitTube, emitBladeStrip, emitLathe, emitRevolve,
  emitSprite, emitCard, emitRibbon, emitImpostor, emitLens,
} from './mesh.js';

// Уровни детализации. px — высота растения на экране (в пикселях при 1080 строк),
// при которой этот уровень ещё показывают; screen — с какой доли высоты экрана
// он включается (то же число идёт в LODGroup Unity). err — допустимая ошибка
// силуэта в пикселях. minPxPerM — LOD0 большого растения всё равно строится
// так, будто его разглядывают с полутора метров («на вытянутой руке»).
export const LODS = [
  { name: 'Вблизи', px: 1350, minPxPerM: 700, err: 0.55, screen: 0.45, cluster: 1 },
  { name: 'Средне', px: 486, err: 0.75, screen: 0.14, cluster: 1 },
  { name: 'Далеко', px: 151, err: 0.9, screen: 0.045, cluster: 1 },
  { name: 'Силуэт', px: 49, err: 1.1, screen: 0.012, cluster: 1.7 },   // на силуэте листья до ~8 px — уже облака
];

// Пороги выбора представления, в пикселях на экране
export const PX = {
  tube: 6.5,        // радиус оси меньше — лента к камере (2 треугольника на отрезок)
  thin: 5,          // то же для черешков, цветоножек и плодоножек (по средней толщине)
  thinLen: 4,       // черешок короче — не рисуем (его закрывают лист и стебель)
  vein: 3,          // черешок с главной жилкой толще этого (средний радиус) — трубкой, иначе черешок лентой
  min: 0.6,         // орган меньше — не рисуем вовсе
  leafCluster: 5,   // лист короче — уходит в облако листвы
  cell: 15,         // размер ячейки облака листвы
  flowerCard: 14,   // головка цветка меньше — плоская карточка с рисунком
  fruitSprite: 8,   // радиус плода меньше — карточка-шарик
  needle: 50,       // колючка длиннее — каждая игла отдельной карточкой
  star: 10,         // пучок больше — карточка-звёздочка; меньше — точки-ареолы в шейдере тела
  ribs: 7,          // рёбра глубже — геометрией; мельче — их рисует шейдер
};

const SEED_COL = srgbToLinear(hexToRgb('#a8875f'));
const WITHERED = srgbToLinear(hexToRgb('#8a7458'));
const FLOOR = 0;

// сколько отрезков нужно дуге длиной lenPx с поворотом ang, чтобы стрелка прогиба была меньше err
const arcSegs = (lenPx, ang, err, max) => (lenPx > 0 && ang > 1e-4) ? clamp(Math.ceil(Math.sqrt(lenPx * ang / (8 * err))), 1, max) : 1;
// сколько граней нужно окружности радиусом rPx (нормали гладкие — допуск чуть больше)
const ringSegs = (rPx, err, min, max) => clamp(Math.ceil(Math.PI * Math.sqrt(Math.max(0, rPx) / (3.2 * err))), min, max);
// направление не уводит точку p под пол: опускаться не ниже fy на длине L
function keepAbove(d, p, L, fy) {
  if (p[1] + d[1] * L >= fy) return d;
  const need = clamp((fy - p[1]) / Math.max(L, 1e-6), -1, 0.35);
  if (d[1] >= need) return d;
  const h = Math.hypot(d[0], d[2]);
  const hd = h > 1e-6 ? [d[0] / h, 0, d[2] / h] : [1, 0, 0];
  const c = Math.sqrt(Math.max(0, 1 - need * need));
  return [hd[0] * c, need, hd[2] * c];
}
// направление не уходит внутрь поверхности с нормалью n (cos угла не меньше minDot)
function keepOut(d, n, minDot) {
  const c = dot(d, n);
  if (c >= minDot) return d;
  return turnBy(d, n, Math.acos(clamp(c, -1, 1)) - Math.acos(minDot));
}

// Упрощение кривой трубки: убираем кольца, без которых силуэт, толщина и цвет
// меняются меньше чем на err пикселя (почти прямые участки, короткие междоузлия).
// Органы-дети ставятся по полной кривой, поэтому сидят на месте.
function simplifyCurve(cs, ts, rads, cols, arcs, pxm, err) {
  const N = cs.length, keep = [0];
  if (N <= 2) { for (let j = 1; j < N; j++) keep.push(j); return keep; }
  const tol = err / pxm, tolR = err * 0.7 / pxm;
  let i = 0;
  while (i < N - 1) {
    let j = i + 1;
    while (j + 1 < N) {
      const jn = j + 1, span = Math.max(1e-9, arcs[jn] - arcs[i]);
      let ok = angleBetween(ts[i], ts[jn]) < 0.6;
      for (let l = i + 1; ok && l < jn; l++) {
        const t = (arcs[l] - arcs[i]) / span;
        const pl = add(mul(cs[i], 1 - t), mul(cs[jn], t));
        if (vlen(sub(cs[l], pl)) > tol || Math.abs(rads[l] - lerp(rads[i], rads[jn], t)) > tolR) ok = false;
        else for (let c = 0; c < 3 && ok; c++) if (Math.abs(cols[l][c] - lerp(cols[i][c], cols[jn][c], t)) > 0.025) ok = false;
      }
      if (!ok) break;
      j = jn;
    }
    keep.push(j); i = j;
  }
  return keep;
}
const pick = (a, keep) => keep.map(i => a[i]);

// ---------- размер растения (быстрый проход без геометрии) ----------
// env — окружение растения: { wall: { z } } — вертикальная стена-опора z = const позади (растение со стороны z больше)
export function measurePlant(inst, ageDays, env) {
  const B = new MeshBuilder();
  run(inst, ageDays, B, { pxm: 1, err: 1, measure: true, env });
  return { min: B.min.slice(), max: B.max.slice() };
}
export function plantSize(bounds) {
  const { min, max } = bounds;
  if (!isFinite(min[0])) return 0.05;
  return Math.max(0.05, max[1] - Math.min(0, min[1]), max[0] - min[0], max[2] - min[2]);
}
// сколько пикселей на метр получит растение такого размера на уровне lod
export function pxPerMeter(lod, size, detail = 1) {
  const L = LODS[clamp(lod | 0, 0, LODS.length - 1)];
  let p = L.px * detail / Math.max(0.05, size);
  if (L.minPxPerM) p = Math.max(p, L.minPxPerM * detail);
  return p;
}

export function buildMesh(inst, ageDays, opts = {}) {
  const B = opts.builder || new MeshBuilder();
  B.clear();
  const lod = clamp(opts.lod | 0, 0, LODS.length - 1);
  const size = opts.size > 0 ? opts.size : plantSize(measurePlant(inst, ageDays, opts.env));
  const pxm = pxPerMeter(lod, size, opts.detail > 0 ? opts.detail : 1);
  run(inst, ageDays, B, { pxm, err: LODS[lod].err, cluster: LODS[lod].cluster, measure: false, size, env: opts.env });
  B.lod = lod; B.pxm = pxm; B.size = size;
  return B;
}

function run(inst, age, B, opt) {
  const ctx = {
    age, B, pxm: opt.pxm, err: opt.err, cluster: opt.cluster || 1, measure: opt.measure, size: opt.size || 1, wall: opt.env && opt.env.wall || null,
    foliage: new Map(), cell: PX.cell / opt.pxm, mass: new Map(), r0: new Map(),
  };
  // семечко: лежит, пока не поднимется росток, потом уходит в землю
  const seedS = 1 - smooth((age - inst.root.birth - 0.15) / 0.5);
  if (seedS > 0.01) {
    B.part = 0;
    if (ctx.measure) B.grow([0, 0.012 * seedS, 0], 0.055 * seedS);
    else if (0.055 * seedS * ctx.pxm > PX.min) {
      const segs = ringSegs(0.055 * seedS * ctx.pxm, ctx.err, 5, 14), rows = clamp(Math.round(segs / 2), 3, 6);
      const prof = [];
      for (let k = 0; k <= rows; k++) {
        const a = -Math.PI / 2 + k / rows * Math.PI;
        prof.push([0.055 * Math.cos(a) * seedS, 0.035 * Math.sin(a) * seedS + 0.012 * seedS]);
      }
      B.mat(KIND.SOLID, 0.5, [0, 0, 0.25, 0]);
      emitLathe(B, [0, 0, 0], UP, [1, 0, 0], [0, 0, 1], prof, segs, () => SEED_COL, 0);
    }
  }
  buildAxis(ctx, inst.root, [0, -0.03, 0], UP, [1, 0, 0], 0, 0);
  if (!ctx.measure) emitFoliage(ctx);
}

// ---------- вспомогательные расчёты по органам (за один проход, с памятью) ----------
// масса плодов, которые несёт орган (для прогиба осей под тяжестью)
function organMass(ctx, o) {
  const c = ctx.mass.get(o);
  if (c !== undefined) return c;
  let w = 0;
  if (ctx.age > o.birth) {
    if (o.kind === 'fruit') {
      const R = o.size * Math.pow(grow(ctx.age, o.birth, o.dur), 0.9);
      w = 4.19 * R * R * R * 1000 * o.elong * Math.max(1, o.grains * 0.6);
    } else if (o.kids) for (const kd of o.kids) w += organMass(ctx, kd.o);
  }
  ctx.mass.set(o, w);
  return w;
}
// текущая толщина оси у основания (с учётом правила да Винчи)
function axisBaseR(ctx, o) {
  const c = ctx.r0.get(o);
  if (c !== undefined) return c;
  let r = 0;
  if (ctx.age > o.birth) {
    let cur = 0;
    for (const sg of o.segs) cur += sg.len * grow(ctx.age, sg.birth, sg.dur);
    const sp = smooth(cur / o.finalLen), em = smooth((ctx.age - o.birth) / Math.max(0.05, o.segs[0].dur * 0.7));
    r = o.radius * lerp(0.25, 1, sp) * em * (o.profile && o.profile.length ? Math.max(0.02, evalCurve(o.profile, 0)) : 1);
    if (o.pipe > 0) {
      const r1 = o.radius * o.tip * lerp(0.6, 1, sp) * em;
      let s2 = r1 * r1;
      for (const kd of o.kids) if (kd.o.kind === 'axis') { const rk = axisBaseR(ctx, kd.o); s2 += rk * rk; }
      r = Math.max(r, o.pipe * Math.sqrt(s2));
    }
  }
  ctx.r0.set(o, r);
  return r;
}

// ---------- ось: стебель / ветка / ствол / тело кактуса / лоза ----------
function buildAxis(ctx, o, P0, d0, n0, rMax, fxBase) {
  const { age, B, pxm, err } = ctx;
  if (age <= o.birth) return;
  const n = o.n, segs = o.segs;
  const ls = new Array(n), gs = new Array(n);
  let m = 0, cur = 0;
  for (let i = 0; i < n; i++) {
    const g = grow(age, segs[i].birth, segs[i].dur);
    gs[i] = g; ls[i] = segs[i].len * g; cur += ls[i];
    if (age > segs[i].birth) m = i + 1;
  }
  if (m === 0) return;
  B.part = o.pi;

  // собственная толщина: с нуля, не толще родителя, конус к верхушке, профиль, расширение у основания
  const sp = smooth(cur / o.finalLen);
  const emerge = smooth((age - o.birth) / Math.max(0.05, segs[0].dur * 0.7));
  let r0 = o.radius * lerp(0.25, 1, sp) * emerge;
  if (rMax) r0 = Math.min(r0, rMax * 0.68);
  const r1 = Math.min(o.radius * o.tip * lerp(0.6, 1, sp) * emerge, r0 * Math.max(1, o.tip));
  const total = Math.max(cur, 1e-5);
  const ownR = arc => {
    const t = clamp01(arc / total);
    let r = r1 + (r0 - r1) * Math.pow(1 - t, 0.8);
    if (o.profile && o.profile.length) r *= Math.max(0.02, evalCurve(o.profile, t));
    if (o.flare) r *= 1 + o.flare * Math.exp(-arc / Math.max(0.01, o.radius * 1.2));
    return r;
  };

  // нагрузка плодами за каждым междоузлием (для прогиба)
  let loads = null;
  if (o.sag > 0) {
    loads = new Float64Array(n);
    for (const kd of o.kids) {
      const w = organMass(ctx, kd.o);
      if (w > 0) for (let i = 0; i <= Math.min(kd.seg, n - 1); i++) loads[i] += w;
    }
  }

  // направления междоузлий: изгиб, спираль, завиток, свет/вес, прогиб, извилистость, пол
  const bendDir = [Math.cos(o.bendAz), 0, Math.sin(o.bendAz)];
  let k = norm(cross(d0, norm(sub(bendDir, mul(d0, dot(bendDir, d0))), perp(d0))), perp(d0));
  let gT = o.gravity >= 0 ? UP : DOWN, gA = Math.abs(o.gravity) * 0.5 / Math.sqrt(n);
  // лазающая ось без опоры не держит себя — никнет и стелется; на опоре растёт как задано
  const gFree = o.climb > 0 ? lerp(o.gravity, -0.45, o.climb) : o.gravity;
  const pts = [P0], dirs = [], arcN = [0];
  let d = d0, p = P0, arc = 0;
  for (let i = 0; i < m; i++) {
    const s = (i + 0.5) / n, g = gs[i], L = Math.max(ls[i], 1e-5);
    if (o.helix) k = rot(k, d, o.helix / n);
    const cw = o.coil ? (Math.pow((i + 1) / n, 3) - Math.pow(i / n, 3)) * o.coil * g : 0;
    d = rot(d, k, o.curvature / n * (0.5 + s) + (1 - g) * o.nod + cw);
    // опора-стена: вдали — тянется к ней, рядом — подходит под углом, на стене — ползёт вдоль неё
    // в ту сторону, куда росла (вверх тянет уже светолюбие), и не падает под своим весом
    let held = false;
    if (o.climb > 0) {
      let g2 = gFree;
      if (ctx.wall) {
        const wz = ctx.wall.z + Math.max(0.003, ownR(arc + L) * 1.1), gap = p[2] - wz;
        const along = norm([d[0], d[1] + 0.03 * o.climb, 0], UP);   // вверх тянет светолюбие (gravity), а не стена
        if (gap < 0.04) { d = turnBy(d, along, o.climb * 0.7); held = true; g2 = Math.max(0, o.gravity); }
        else if (gap < 0.45) { d = turnBy(d, norm(add(along, [0, 0, -0.6])), o.climb * 0.35); g2 = o.gravity; }
        else d = turnBy(d, [0, 0, -1], o.climb * 0.15);
      }
      gT = g2 >= 0 ? UP : DOWN; gA = Math.abs(g2) * 0.5 / Math.sqrt(n);
    }
    if (gA > 0) d = turnToward(d, gT, gA);
    if (loads && loads[i] > 0) {
      const rr = Math.max(1e-4, ownR(arc + L * 0.5));
      const stiff = 0.05 * Math.pow(rr / 0.005, 3);
      d = turnBy(d, DOWN, o.sag * (held ? 0.35 : 1.4) / n * loads[i] / (loads[i] + stiff));   // на опоре ось держат усики
    }
    if (segs[i].wobAng) { const pn = perp(d); d = rot(d, azDir(pn, cross(d, pn), segs[i].wobA), segs[i].wobAng); }
    if (ctx.wall) {                                  // сквозь стену не проходит ни одна ось
      const wz = ctx.wall.z + Math.max(0.003, ownR(arc + L) * 1.1);
      if (p[2] + d[2] * L < wz) d = norm([d[0], d[1], (wz - p[2]) / L], d);
    }
    d = norm(keepAbove(d, p, L, FLOOR + Math.max(0.002, ownR(arc + L) * 0.9)), d);
    k = norm(sub(k, mul(d, dot(k, d))), perp(d));
    dirs.push(d); p = madd(p, d, L); pts.push(p); arc += L; arcN.push(arc);
  }

  // правило да Винчи: ниже каждой ветки ось толще на её «трубку»
  let pipeKids = null;
  if (o.pipe > 0) {
    pipeKids = [];
    for (const kd of o.kids) if (kd.o.kind === 'axis' && kd.seg < m && age > kd.o.birth) {
      const rk = axisBaseR(ctx, kd.o);
      if (rk > 0) pipeKids.push([arcN[kd.seg] + kd.frac * ls[kd.seg], rk * rk, Math.max(rk * 2.5, 0.008)]);
    }
  }
  const radiusAt = a => {
    let r = ownR(a);
    if (pipeKids) {
      let s2 = r1 * r1;
      for (const [ka, r2, w] of pipeKids) s2 += r2 * (1 - smooth((a - ka + w) / (1.5 * w)));
      r = Math.max(r, o.pipe * Math.sqrt(s2));
    }
    return rMax ? Math.min(r, rMax * 0.7) : r;
  };

  // касательные в узлах и число отрезков в каждом междоузлии — по пикселям
  const tg = new Array(m + 1);
  for (let i = 0; i <= m; i++) tg[i] = i === 0 ? norm(add(d0, dirs[0]), dirs[0]) : (i < m ? norm(add(dirs[i - 1], dirs[i]), dirs[i]) : dirs[m - 1]);
  const S = new Array(m), nodeIdx = [0];
  for (let i = 0; i < m; i++) {
    let si = 1;
    if (!ctx.measure) {
      si = arcSegs(ls[i] * pxm, angleBetween(tg[i], tg[i + 1]), err * (o.radius * pxm < 1.5 ? 3 : 1), 10);
      const a0 = arcN[i], a1 = arcN[i + 1];
      const dev = Math.abs(radiusAt((a0 + a1) / 2) - (radiusAt(a0) + radiusAt(a1)) / 2) * pxm;
      if (dev > err) si = Math.max(si, clamp(Math.ceil(Math.sqrt(dev / err)), 1, 10));
    }
    S[i] = si; nodeIdx.push(nodeIdx[i] + si);
  }
  const cs = [], ts = [], arcs = [], nodeOf = [], nodeDist = [];
  for (let i = 0; i < m; i++) {
    const L = Math.max(ls[i], 1e-5), t0 = mul(tg[i], L), t1 = mul(tg[i + 1], L);
    for (let q = i === 0 ? 0 : 1; q <= S[i]; q++) {
      const f = q / S[i];
      const [pos, tan] = hermite(pts[i], t0, pts[i + 1], t1, f);
      cs.push(pos); ts.push(norm(tan, dirs[i])); arcs.push(arcN[i] + f * L);
      nodeOf.push(f <= 0.5 ? i : i + 1); nodeDist.push((f <= 0.5 ? f : 1 - f) * L);
    }
  }
  const ns = [], bs = [];
  let nn = n0;
  for (let j = 0; j < cs.length; j++) {
    nn = norm(sub(nn, mul(ts[j], dot(nn, ts[j]))), perp(ts[j]));
    ns.push(nn); bs.push(cross(ts[j], nn));
  }

  // утолщения в узлах, где сидят органы
  const swellN = new Float64Array(n + 1);
  if (o.swell > 0) for (const kd of o.kids) {
    if (kd.frac === 1 && kd.seg + 1 < n && age > kd.o.birth) {
      swellN[kd.seg + 1] = Math.max(swellN[kd.seg + 1], grow(age, kd.o.birth, kd.o.dur || kd.o.budDur || 0.5));
    }
  }
  const youngLen = Math.max(0.02, Math.min(0.3, o.finalLen * 0.25));
  const rads = [], cols = [], fx = [];
  let maxR = 0;
  for (let j = 0; j < cs.length; j++) {
    let r = radiusAt(arcs[j]);
    const sw = swellN[nodeOf[j]];
    if (sw > 0) r *= 1 + sw * o.swell * Math.exp(-Math.pow(nodeDist[j] / (2.2 * Math.max(r, 1e-4)), 2));
    rads.push(r); maxR = Math.max(maxR, r);
    let c = mixC(o.colBase, o.col, smooth(arcs[j] / o.finalLen * 3));
    c = mixC(c, o.colYoung, smooth(1 - (arc - arcs[j]) / youngLen) * 0.45);
    cols.push(c);
    fx.push(fxBase + arcs[j] * o.sway * 0.9);
  }
  const rLast = rads[rads.length - 1];
  const capH = rLast * (0.35 + 0.75 * o.cap);
  const ribDepthPx = o.ribs > 0 ? maxR * o.ribDepth * pxm : 0;
  const realRibs = !ctx.measure && ribDepthPx >= PX.ribs;

  if (ctx.measure) {
    for (let j = 0; j < cs.length; j++) B.grow(cs[j], rads[j]);
  } else {
    const rPx = maxR * pxm;
    const keep = simplifyCurve(cs, ts, rads, cols, arcs, pxm, err);
    const T = { cs: pick(cs, keep), ts: pick(ts, keep), ns: pick(ns, keep), bs: pick(bs, keep), rads: pick(rads, keep),
      cols: pick(cols, keep), fx: pick(fx, keep), arcs: pick(arcs, keep) };
    if (rPx < PX.tube) {
      if (arc * pxm >= 1.5 && rPx >= 0.3) emitRibbon(B, T.cs, T.ts, T.rads, T.cols, T.fx, T.arcs, o.rnd);
    } else {
      let radial = ringSegs(rPx, err, 3, 24);
      if (realRibs) radial = Math.max(radial, o.ribs * (ribDepthPx > 25 ? 4 : 3));
      const capRings = clamp(Math.round(Math.sqrt(rLast * pxm / 4)), 1, 5);
      const ar = areoleParams(ctx, o, cur);
      const barkFreq = clamp(Math.round(TAU * r0 / 0.025), 4, 16);
      B.mat(KIND.SOLID, o.rnd,
        [o.bark, o.bark > 0 ? barkFreq : ar.off, 0, o.ribs > 0 ? (realRibs ? -o.ribDepth : o.ribDepth) : 0],
        [o.ribs, o.ribPhase, ar.spacing, ar.size]);
      emitTube(B, T, radial, realRibs ? o.ribs : 0, o.ribDepth, o.ribPhase, capH, capRings);
    }
  }

  // дети
  const sampleAt = (seg, frac) => {
    const x = clamp(nodeIdx[seg] + frac * S[seg], 0, cs.length - 1);
    const i0 = Math.floor(x), i1 = Math.min(i0 + 1, cs.length - 1), t = x - i0;
    const pp = add(mul(cs[i0], 1 - t), mul(cs[i1], t));
    const tgv = norm(add(mul(ts[i0], 1 - t), mul(ts[i1], t)), ts[i0]);
    let nv = add(mul(ns[i0], 1 - t), mul(ns[i1], t));
    nv = norm(sub(nv, mul(tgv, dot(nv, tgv))), perp(tgv));
    return { p: pp, t: tgv, n: nv, b: cross(tgv, nv), r: lerp(rads[i0], rads[i1], t), fx: lerp(fx[i0], fx[i1], t) };
  };
  const capped = m === n && capH > 0;
  const tiny = new Map();   // крохотные плоды-карточки по частям: сольются в одну карточку (колос вдали)
  for (const kd of o.kids) {
    if (kd.seg >= m || age <= kd.o.birth) continue;
    const at = sampleAt(kd.seg, kd.frac);
    const A = at.t, O = azDir(at.n, at.b, kd.az);
    const sr = at.r * (realRibs || ctx.measure ? ribShape(kd.az, o.ribs, o.ribDepth, o.ribPhase)[0] : 1);
    const atTip = kd.seg === n - 1 && kd.frac === 1 && m === n;
    // на верхушке с куполом орган садится прямо на поверхность купола
    let base = null, surfN = O;
    if (atTip && capped) {
      const phi = Math.atan(Math.tan(Math.min(kd.angle, 1.45)) * Math.max(sr, 1e-5) / Math.max(capH, 1e-5));
      base = add(madd(at.p, A, capH * Math.cos(phi)), mul(O, sr * Math.sin(phi)));
      surfN = norm(add(mul(A, Math.cos(phi) / Math.max(capH, 1e-6)), mul(O, Math.sin(phi) / Math.max(sr, 1e-6))), A);
    } else if (atTip && kd.angle < 0.2) { base = at.p; surfN = A; }
    const dir = rot(A, norm(cross(A, O), perp(A)), kd.angle);
    switch (kd.o.kind) {
      case 'axis': {
        let d2 = dir;
        if (ctx.wall && at.p[2] - ctx.wall.z < 0.45) {
          if (kd.o.climb > 0) {
            // лазающая ветка у стены сразу ложится в её плоскость: азимут превращается в наклон
            // вбок от родителя (треугольная волна — веер ровный, соседи через 180° — в разные стороны)
            const Ap = norm([A[0], A[1], 0], UP);
            let al = kd.angle * Math.asin(Math.sin(kd.az)) * 2 / Math.PI;
            // на лежачем родителе (ус у земли) светолюбивая ветка встаёт со стороны неба, висячая — с другой
            if (kd.o.gravity !== 0 && Math.abs(Ap[1]) < 0.7) al = Math.abs(al) * (Ap[0] * kd.o.gravity >= 0 ? 1 : -1);
            const c = Math.cos(al), s = Math.sin(al);
            d2 = turnBy(dir, [Ap[0] * c - Ap[1] * s, Ap[0] * s + Ap[1] * c, 0], kd.o.climb * 3);
          } else if (kd.o.gravity < 0 && at.p[2] - ctx.wall.z < 0.25) d2 = keepOut(dir, [0, 0, 1], 0.7);   // гроздь висит перед листвой
        }
        // развилка на верхушке: ветка начинается внутри ствола, сбоку от оси, — получается плавная «рогатка»
        buildAxis(ctx, kd.o, atTip ? madd(madd(at.p, O, sr * 0.32), A, -sr * 0.45) : madd(at.p, O, sr * 0.15), d2, O, at.r, at.fx); break;
      }
      case 'leaf':
        buildLeaf(ctx, kd.o, base || at.p, base ? at.r * 0.3 : sr, A, O, kd.angle, at.fx); break;
      case 'flower': {
        const tf = tinyFlowerSize(ctx, kd.o);
        if (tf) {
          // крохотный цветок (или плод на нём) — в общую гроздь с соседями по этой оси
          const fb = base || madd(at.p, O, sr * 0.9), c = madd(fb, dir, tf.H / 2);
          let e = tiny.get(kd.o.pi);
          if (!e) { e = { n: 0, sum: [0, 0, 0], first: c, last: c, dir, H: 0, W: 0, col: [0, 0, 0], fx: 0, o: kd.o, col2: kd.o.sepalCol }; tiny.set(kd.o.pi, e); }
          e.n++; e.sum = add(e.sum, c); e.last = c; e.H = Math.max(e.H, tf.H); e.W = Math.max(e.W, tf.W);
          e.col = add(e.col, tf.col); e.fx += at.fx;
          break;
        }
        const rT = Math.min(atTip ? at.r : at.r * 0.5, kd.o.size * 0.1 + 0.004);
        const fb = base ? madd(base, surfN, -Math.min(capH || rT, rT) * 0.8) : madd(at.p, O, sr * 0.8);
        // лепестки не протыкают родителя, если родитель — крупное тело (кактус), а не стебелёк
        buildFlower(ctx, kd.o, fb, dir, rT, at.fx, at.r > kd.o.size * 0.4 ? surfN : null); break;
      }
      case 'fruit': {
        const fb = base || madd(at.p, O, sr * 0.9);
        const t = tinyFruitSize(ctx, kd.o);
        if (!t) { buildFruit(ctx, kd.o, fb, dir, at.fx); break; }
        let e = tiny.get(kd.o.pi);
        const c = madd(fb, dir, t.H / 2);
        if (!e) { e = { n: 0, sum: [0, 0, 0], first: c, last: c, dir, H: 0, W: 0, col: [0, 0, 0], fx: 0, o: kd.o, col2: kd.o.awnCol }; tiny.set(kd.o.pi, e); }
        e.n++; e.sum = add(e.sum, c); e.last = c; e.H = Math.max(e.H, t.H); e.W = Math.max(e.W, t.W);
        e.col = add(e.col, t.col); e.fx += at.fx;
        break;
      }
      case 'spines': buildSpines(ctx, kd.o, base || madd(at.p, O, sr), base ? surfN : dir, A, at.fx); break;
    }
  }
  // колос вдали: одна вытянутая карточка вдоль всех его крохотных колосков
  for (const e of tiny.values()) {
    const ax = sub(e.last, e.first), span = vlen(ax);
    const halfH = span / 2 + e.H / 2, halfW = e.W * 1.5;
    if (Math.max(halfW, halfH) * pxm < PX.min) continue;
    B.part = e.o.pi;
    emitSprite(B, mul(e.sum, 1 / e.n), span > 1e-6 ? mul(ax, 1 / span) : e.dir, halfW, halfH, mul(e.col, 1 / e.n),
      SPR.BERRY + AXIAL, 0, e.col2, 0, e.o.rnd, e.fx / e.n, 0);
  }
}
// цветок вдали: головка и плод на ней мельче трёх пикселей — вернёт размеры для слияния в гроздь, иначе null
function tinyFlowerSize(ctx, o) {
  const { age, pxm } = ctx;
  if (ctx.measure || age <= o.birth) return null;
  let W = 0, H = 0, col = null, fg = 0;
  for (const kd of o.kids) {
    if (kd.o.kind !== 'fruit' || age <= kd.o.birth) continue;
    const t = tinyFruitSize(ctx, kd.o);
    if (!t) return null;                                    // плод уже заметен — рисуем по-честному
    const g = grow(age, kd.o.birth, kd.o.dur);
    if (g > fg) { fg = g; col = t.col; }
    W = Math.max(W, t.W); H = Math.max(H, t.H);
  }
  const bud = grow(age, o.birth, o.budDur), op = grow(age, o.openStart, o.openDur);
  const wi = isFinite(o.witherStart) ? grow(age, o.witherStart, o.witherDur) : 0;
  const closed = op < 0.35 || wi >= 0.9;
  const R = o.size * smooth(bud) * (1 - 0.45 * wi) * (closed ? 0.3 : 1) + o.center * 0.5 * smooth(bud);
  if (2 * R * pxm >= 3 || 2 * W * pxm >= 3) return null;
  if (fg < 0.3) col = closed ? o.sepalCol : o.petal;
  return { W: Math.max(W, R * 0.8), H: Math.max(H, R * 1.6), col };
}
// плод-карточка меньше полутора пикселей: вернёт его размеры (для слияния), иначе null
function tinyFruitSize(ctx, o) {
  if (ctx.measure) return null;
  const spike = o.grains > 1 || o.awn > 0;
  const g = grow(ctx.age, o.birth, o.dur), R = o.size * Math.pow(g, 0.9);
  const W = spike ? R / (0.36 + 0.12 / Math.max(1, o.grains)) : R;
  if (W * ctx.pxm >= (spike || o.point >= 0.25 ? 1.5 : 2)) return null;   // ягоды мельче 2 px — тоже в одну гроздь
  const rip = grow(ctx.age, o.ripenStart, o.ripenDur);
  return { W, H: 2 * R * o.elong * (1 + (spike ? o.awn * smooth(g * 1.2) * 0.5 : 0)), col: mixC(o.unripe, o.ripe, clamp01(rip * 1.15 - 0.08)) };
}

// как рисовать пучок колючек на этом уровне
function spineMode(ctx, o) {
  const lenPx = o.length * smooth(grow(ctx.age, o.birth, o.dur)) * ctx.pxm;
  return lenPx >= PX.needle ? 'needles' : lenPx >= PX.star ? 'star' : 'none';
}
// когда колючки слишком мелкие для карточек — тело кактуса рисует ареолы сам
function areoleParams(ctx, o, cur) {
  const a = o.areoles, none = { off: 0, spacing: 0, size: 0 };
  if (!a || !a.organ || ctx.age <= a.organ.birth || spineMode(ctx, a.organ) !== 'none') return none;
  const spacing = Math.max(1e-4, (a.to - a.from) * cur / a.count);
  const g = smooth(grow(ctx.age, a.organ.birth, a.organ.dur));
  return { off: a.from * cur + 0.25 * spacing, spacing, size: clamp(a.organ.length / spacing * 0.25, 0.07, 0.2) * g };
}

// ---------- тень внутри кроны: «освещённость» места (0 — глубоко внутри, 1 — снаружи сверху) ----------
function exposure(ctx, p, d) {
  const s = Math.max(0.05, ctx.size);
  const radial = smooth(Math.hypot(p[0], p[2]) / (s * 0.38));
  const high = smooth((p[1] / s - 0.35) / 0.6);
  const up = d ? d[1] * 0.5 + 0.5 : 0.6;
  return clamp01(0.42 * radial + 0.28 * high + 0.3 * up);
}

// ---------- облака листвы: мелкие листья копятся по ячейкам и рисуются карточками ----------
function addFoliage(ctx, p, len, area, col, light, fb, pi) {
  const c = ctx.cell;
  const key = Math.floor(p[0] / c) + ',' + Math.floor(p[1] / c) + ',' + Math.floor(p[2] / c);
  let e = ctx.foliage.get(key);
  if (!e) { e = { p: [0, 0, 0], n: 0, len: 0, area: 0, col: [0, 0, 0], light: [0, 0, 0], fb: 0, pi }; ctx.foliage.set(key, e); }
  e.p = add(e.p, p); e.n++; e.len += len; e.area += area; e.col = add(e.col, col); e.light = add(e.light, light); e.fb += fb;
}
function emitFoliage(ctx) {
  const B = ctx.B;
  for (const [key, e] of ctx.foliage) {
    const inv = 1 / e.n, len = e.len * inv;
    const R = Math.max(ctx.cell * 0.7, len * 0.75);
    const leaves = clamp(Math.round(3 + e.n * 1.5), 4, 12);
    // густота: настоящая площадь листьев в ячейке против площади карточки — густая крона рисуется сплошной шапкой
    const cover = Math.min(1, e.area / (Math.PI * R * R));
    const ls = clamp(Math.max(len / (1.02 * R), Math.sqrt(cover * Math.PI / leaves) / 0.51), 0.2, 2.18);
    B.part = e.pi;
    emitSprite(B, mul(e.p, inv), null, R, R, mul(e.col, inv), SPR.FOLIAGE, leaves + (ls - 0.2) / 2,
      mul(e.light, inv), 0, (hashStr(key) % 997) / 997, e.fb * inv, 0.4);
  }
}

// ---------- тонкая трубка по кривой: черешок, плодоножка, цветоножка ----------
function thinTube(ctx, cs, ts, n0, rads, col, fx, rnd, cap) {
  const { B, pxm, err } = ctx;
  let rMaxPx = 0, rSum = 0, len = 0;
  for (let j = 0; j < cs.length; j++) { rMaxPx = Math.max(rMaxPx, rads[j] * pxm); rSum += rads[j]; if (j) len += vlen(sub(cs[j], cs[j - 1])); }
  if (ctx.measure) { for (let j = 0; j < cs.length; j++) B.grow(cs[j], rads[j]); return; }
  if (len * pxm < PX.thinLen) return;
  const cols = cs.map(() => col), arcs = [0];
  for (let j = 1; j < cs.length; j++) arcs.push(arcs[j - 1] + vlen(sub(cs[j], cs[j - 1])));
  if (rSum / cs.length * pxm < PX.thin) { emitRibbon(B, cs, ts, rads, cols, fx, arcs, rnd); return; }
  const ns = [], bs = [];
  let nn = n0;
  for (let j = 0; j < cs.length; j++) {
    nn = norm(sub(nn, mul(ts[j], dot(nn, ts[j]))), perp(ts[j]));
    ns.push(nn); bs.push(cross(ts[j], nn));
  }
  B.mat(KIND.SOLID, rnd);
  emitTube(B, { cs, ts, ns, bs, rads, cols, fx, arcs }, ringSegs(rMaxPx, err, 3, 8), 0, 0, 0, cap ? rads[rads.length - 1] * 0.7 : 0, cap ? 1 : 0);
}
// Черешок и главная жилка — одна трубка: начинается внутри стебля с утолщением,
// идёт по черешку и уходит в лист по средней линии, сужаясь к нулю.
// Так лист не «приклеен»: стебель плавно переходит в него и даёт объём.
function veinTube(ctx, cs, ts, n0, rads, cols, fx, rnd, petioleN) {
  const { B, pxm, err } = ctx;
  if (ctx.measure || cs.length < 2) return;
  let rSum = 0, rMax = 0;
  for (let j = 0; j < cs.length; j++) { rSum += rads[j]; rMax = Math.max(rMax, rads[j]); }
  const arcs = [0];
  for (let j = 1; j < cs.length; j++) arcs.push(arcs[j - 1] + vlen(sub(cs[j], cs[j - 1])));
  if (rSum / cs.length * pxm >= PX.vein) {
    const ns = [], bs = [];
    let nn = n0;
    for (let j = 0; j < cs.length; j++) {
      nn = norm(sub(nn, mul(ts[j], dot(nn, ts[j]))), perp(ts[j]));
      ns.push(nn); bs.push(cross(ts[j], nn));
    }
    B.mat(KIND.SOLID, rnd, [0, 0, 0.15, 0]);
    emitTube(B, { cs, ts, ns, bs, rads, cols, fx, arcs }, ringSegs(rMax * pxm, err, 3, 8), 0, 0, 0, 0, 0);
    return;
  }
  // тонкая: только черешок лентой (жилку дорисует шейдер листа); тоньше ~0.8 px его за листом не видно
  const n = Math.max(2, petioleN);
  if (arcs[n - 1] * pxm < PX.thinLen || rSum / cs.length * pxm < 0.4) return;
  emitRibbon(B, cs.slice(0, n), ts.slice(0, n), rads.slice(0, n), cols.slice(0, n), fx.slice(0, n), arcs.slice(0, n), rnd);
}
// изогнутая кривая Эрмита, разбитая по пикселям
function hermiteCurve(ctx, a, ta, b, tb, maxSegs) {
  const span = vlen(sub(b, a));
  const nSeg = ctx.measure ? 1 : arcSegs(span * ctx.pxm, angleBetween(norm(ta), norm(tb)), ctx.err, maxSegs);
  const cs = [], ts = [];
  for (let k = 0; k <= nSeg; k++) {
    const [p, t] = hermite(a, ta, b, tb, k / nSeg);
    cs.push(p); ts.push(norm(t, norm(tb)));
  }
  return { cs, ts };
}

// ---------- лист ----------
function buildLeaf(ctx, o, nodeP, stemR, A, O, angle, fxBase) {
  const { age, B, pxm, err } = ctx;
  const g = grow(age, o.birth, o.dur);
  const total = o.length * Math.pow(g, 0.85);
  if (total < 1e-4) return;
  B.part = o.pi;
  const phi = lerp(0.2, angle + o.angJ, smooth(g * 1.15));
  const start = madd(nodeP, O, stemR * 0.2);          // основание — внутри стебля
  let dir = norm(add(mul(A, Math.cos(phi)), mul(O, Math.sin(phi))));
  dir = norm(keepAbove(dir, start, total * 0.8, FLOOR + 0.004), dir);
  let side0 = norm(cross(A, O), perp(dir));
  // у стены лист ложится вдоль неё лицом наружу (как у плюща и винограда): черешок уходит вбок
  // от стебля в плоскости стены — соседние листья по разные стороны, — пластина чуть свисает
  if (ctx.wall && start[2] - ctx.wall.z < total * 0.8) {
    const Az = norm([A[0], A[1], 0], UP), sd = norm(cross([0, 0, 1], Az), [1, 0, 0]);
    const sg = dot(O, sd) + O[2] >= 0 ? 1 : -1;
    const along = norm(add(mul(sd, sg * Math.sin(phi)), mul(Az, Math.cos(phi))), sd);
    dir = norm(add(mul(turnBy(along, DOWN, 0.3), 0.93), [0, 0, 0.37]));
    side0 = norm(cross([0, 0, 1], dir), side0);
  }
  side0 = norm(sub(side0, mul(dir, dot(side0, dir))), perp(dir));
  const pl = total * o.petiole;
  const pr = Math.min(o.petioleWidth, stemR * 0.42) * Math.sqrt(g);
  // черешок: выходит из стебля почти вдоль него и плавно отгибается к листу
  let bladeStart = madd(start, dir, stemR * 0.6), pet = null;
  if (pl > 1e-4 && pr > 1e-5) {
    const pEnd = madd(start, dir, pl + stemR * 0.8);
    const span = vlen(sub(pEnd, start));
    pet = hermiteCurve(ctx, start, mul(norm(add(mul(A, 0.55), mul(dir, 0.45))), span), pEnd, mul(dir, span), 4);
    bladeStart = pEnd;
  }
  const bl = Math.max(1e-4, total - pl);
  const wid = bl * o.width * lerp(0.35, 1, smooth(g));
  if (ctx.measure) { B.grow(start, pr * 2); B.grow(bladeStart, wid); B.grow(madd(bladeStart, dir, bl), wid); return; }

  const lenPx = bl * pxm, widPx = wid * pxm;
  if (lenPx < PX.min) return;
  const young = clamp01((1 - g) * 0.8 + o.tint);
  let baseCol = mixC(o.col, o.young, young);
  if (o.shade > 0) baseCol = scaleC(baseCol, 1 - o.shade * 0.6 * (1 - exposure(ctx, madd(bladeStart, dir, bl * 0.5), dir)));
  const fxLeaf = u => [fxBase + (pl + u * bl) * o.sway * 0.3, u * o.sway];
  // мелкий лист (или веточка-карточка, чьи листочки уже мельче ~4 px) — в облако листвы
  if (lenPx < PX.leafCluster * ctx.cluster * (o.cluster > 1 ? 2.8 : 1)) {
    addFoliage(ctx, madd(bladeStart, dir, bl * 0.5), bl, bl * wid * 1.3 * (o.cluster > 1 ? 0.8 : 1), baseCol, o.light, fxLeaf(0.5)[0], o.pi);
    return;
  }
  const round = clamp((o.thickness - 0.06) / 0.14, 0, 1);
  const bend = o.droop * smooth(g);
  const fold = lerp(1.3, o.fold, smooth(g * 1.1)) * (1 - round * 0.7);
  const curl = o.curl * smooth(g);
  // веточка-карточка: шейдер рисует на ней o.cluster листочков
  if (o.cluster > 1) {
    emitBladeStrip(B, bladeStart, dir, side0, {
      rows: arcSegs(lenPx, Math.abs(bend) + Math.abs(o.twist * g) * 0.5, err * 2.5, 5), cols: 2, full: true,
      len: bl, wid, bend, bendPow: 1.4, lateral: o.lateral * g, twist: o.twist * g,
      fx: fxLeaf, rnd: o.rnd, color: (u, v, under) => mixC(baseCol, o.light, (1 - u) * 0.1 + (under ? 0.3 : 0)),
      sh: [o.cluster + clamp(o.widest, 0.15, 0.85), bl / Math.max(wid, 1e-5), o.teethCode, 0.36],
      sh2: [o.shapeB, 6 + Math.min(0.99, o.wave * 0.9), 0, o.veins],
    });
    return;
  }
  let rows = arcSegs(lenPx, Math.abs(bend) + Math.abs(o.lateral * g) + Math.abs(o.twist * g) * 0.5, err, 10);
  // волна края: крупной геометрией — только когда рядов хватает; мелкую рябь рисует шейдер
  let wave = o.wave * 0.6 * smooth(g);
  if (wave * widPx > 6 && lenPx > 150) rows = Math.max(rows, 6);
  if (rows < 5) wave = 0;
  const tipA = o.tipAmount;
  const color = (u, v, under) => {
    let c = mixC(baseCol, o.light, (1 - u) * 0.12);
    if (tipA > 0) c = mixC(c, o.tipCol, smooth((u - (1 - tipA)) / Math.max(0.05, tipA)));
    return under ? mixC(c, o.light, 0.35) : c;
  };
  const thick = o.thickness * 2 * wid;
  if (round > 0.3 && thick * pxm > 3 && lenPx > 60) {
    // мясистый лист суккулента вблизи: замкнутая линза — объём без дыр
    emitLens(B, bladeStart, dir, side0, {
      rows: clamp(Math.round(Math.sqrt(lenPx) * 0.55), 4, 12), segs: widPx > 100 ? 10 : widPx > 40 ? 8 : 6,
      len: bl, wid, thick, A: o.shapeA, Bx: o.shapeB, bend, bendPow: 1.6, twist: o.twist * g,
      fold: Math.max(0, fold) * 0.8, keel: 0.5, channel: 0.4, gloss: 0.12, fx: fxLeaf, rnd: o.rnd,
      color: (u, v, under) => mixC(color(u, v, under), scaleC(baseCol, 0.88), Math.pow(Math.abs(v), 4) * 0.25),
    });
    return;
  }
  // объём: вблизи пластина выгнута (края ниже жилки) — пять столбцов вершин; шейдер дорисовывает
  // скругление светом. Вдали — плоская лента из двух столбцов.
  const dome = 0.16;
  const curlPx = (Math.abs(curl) + wave * 0.5) * widPx;
  let cols = Math.abs(fold) * widPx > 3 * err || curlPx > 3 * err || dome * widPx > 3 * err ? 3 : 2;
  if (widPx > 30 && (Math.abs(curl) + Math.abs(fold) * 0.5 + dome) * widPx > 7 * err) cols = 5;
  const blade = emitBladeStrip(B, bladeStart, dir, side0, {
    rows, cols, len: bl, wid, bend, bendPow: 1.6, lateral: o.lateral * g, twist: o.twist * g, asym: o.asym,
    fold, cup: -dome, curl, wave, waveFreq: 7, wavePhase: o.phase,
    fx: fxLeaf, color, rnd: o.rnd,
    sh: [o.shapeA, o.shapeB, o.teethCode, o.lobeCode],
    sh2: [o.notch, Math.min(0.99, o.wave * 0.9), o.heart, Math.round(clamp(0.45 + Math.abs(fold) * 0.4, 0, 1) * 10) + Math.min(0.99, o.veins)],
  });
  // черешок + главная жилка одной трубкой (у узких листьев злаков жилку рисует только шейдер)
  if (!pet && o.width < 0.15) return;
  const rv = pr > 1e-5 ? pr : Math.min(stemR * 0.3, wid * 0.09);
  const midLen = 0.72;
  const cs = [], ts = [], rads = [], cols2 = [], fx = [];
  const vcol = mixC(o.col, o.light, 0.4);
  if (pet) {
    for (let k = 0; k < pet.cs.length; k++) {
      const t = k / (pet.cs.length - 1);
      cs.push(pet.cs[k]); ts.push(pet.ts[k]); rads.push(rv * (1 + 0.85 * Math.pow(1 - t, 3)));
      cols2.push(vcol); fx.push(fxBase + t * pl * o.sway * 0.3);
    }
  } else { cs.push(start); ts.push(dir); rads.push(rv * 1.6); cols2.push(vcol); fx.push(fxBase); }
  const nb = blade.mids.length - 1, petN = cs.length;
  for (let k = 1; k <= nb; k++) {
    const u = k / nb;
    if (u > midLen + 1e-6 && k > 1) break;
    const t = Math.min(1, u / midLen), rk = rv * lerp(1, 0.12, Math.pow(t, 0.8));
    if (rk * pxm < 0.9 && k > 1) break;                  // дальше жилка тоньше пикселя — её дорисует шейдер
    cs.push(blade.mids[k]); ts.push(blade.tans[k]); rads.push(rk);
    cols2.push(mixC(vcol, baseCol, t * 0.6)); fx.push(fxLeaf(u)[0]);
  }
  veinTube(ctx, cs, ts, blade.Ns[0], rads, cols2, fx, o.rnd, petN);
}

// ---------- цветок ----------
function buildFlower(ctx, o, base, dir, rTip, fxBase, surfN) {
  const { age, B, pxm, err } = ctx;
  if (age <= o.birth) return;
  B.part = o.pi;
  const bud = grow(age, o.birth, o.budDur);
  const op = grow(age, o.openStart, o.openDur);
  const wi = isFinite(o.witherStart) ? grow(age, o.witherStart, o.witherDur) : 0;
  // когда наливается плод, головка цветка клонится под его весом
  let fg = 0, hang = 0;
  for (const kd of o.kids) if (age > kd.o.birth) { fg = Math.max(fg, grow(age, kd.o.birth, kd.o.dur)); hang = Math.max(hang, kd.o.hang || 0); }
  let A = fg > 0 ? turnToward(dir, DOWN, hang * smooth(fg) * 0.85) : dir;
  if (surfN) A = keepOut(A, surfN, 0.35);
  let c = base, rT = rTip, fxF = fxBase;
  // цветоножка: тонкий стебелёк, на котором голова поворачивается
  const stalk = o.stalk * smooth(bud * 1.6);
  if (stalk > 1e-4) {
    const sr = Math.max(0.0007, Math.min(rTip * 0.8, o.size * 0.05 + 0.0008)) * lerp(0.5, 1, smooth(bud));
    const end = add(madd(base, dir, stalk * 0.62), mul(A, stalk * 0.4));
    const { cs, ts } = hermiteCurve(ctx, base, mul(dir, stalk), end, mul(A, stalk), 5);
    const fx = cs.map((_, k) => fxBase + k / (cs.length - 1) * stalk * o.sway * 2);
    thinTube(ctx, cs, ts, perp(dir), cs.map((_, k) => sr * (1 + 0.25 * k / (cs.length - 1))), o.sepalCol, fx, o.rnd, false);
    c = end; rT = sr * 1.25; fxF = fx[fx.length - 1];
  }
  const nR = perp(A), bR = cross(A, nR);
  const S = o.size;
  const recR = lerp(rT, o.center * lerp(0.8, 1, op) + rT * 0.3, smooth(bud));
  const recH = (0.07 * (S / 0.36) + 0.004) * smooth(bud);
  const tubeH = S * o.tube * smooth(bud);                 // трубка цветка (у кактуса — с чешуйками)
  const c0 = madd(c, A, recH + tubeH);
  const kidsFruit = () => {
    for (const kd of o.kids) {
      if (age <= kd.o.birth || kd.o.kind !== 'fruit') continue;
      const O = azDir(nR, bR, kd.az);
      buildFruit(ctx, kd.o, c0, rot(A, norm(cross(A, O), perp(A)), kd.angle), fxF);
    }
  };
  if (ctx.measure) { B.grow(c0, S * 1.1 * smooth(bud) + recR); kidsFruit(); return; }

  // мелкая головка — одна карточка с рисунком цветка (или бутона)
  const headR = S * smooth(bud) * (1 - 0.45 * wi) + recR + tubeH * 0.3;
  const headPx = headR * 2 * pxm;
  // у многолепестковой корзинки мелкие детали теряются раньше — карточка включается на большем размере
  if (headPx < PX.flowerCard * (1 + Math.max(0, o.petals.length - 6) / 16)) {
    if (headPx > PX.min * 2) {
      if (op < 0.35 || wi >= 0.9) {
        // бутон или облетевший цветок — шарик цвета чашечки
        const rb = Math.max(recR, S * smooth(bud) * 0.28) * (wi >= 0.9 ? 0.7 : 1);
        emitSprite(B, madd(c, A, rb), A, rb * 0.8, rb, mixC(o.sepalCol, o.petal, op * 0.6), SPR.BERRY + AXIAL, 0, o.sepalCol, 0, o.rnd, fxF, 0);
      } else {
        const R = S * smooth(bud) * Math.max(0.45, Math.sin(Math.min(1.5, lerp(0.1, o.open, smooth(op))))) * (1 - 0.45 * wi) + recR * 0.5;
        const pc = wi > 0 ? mixC(o.petal, WITHERED, wi * 0.6) : o.petal;
        // ширина лепестка в долях сектора между соседними лепестками
        const np = Math.max(3, o.petals.length);
        const wd = Math.atan(o.width / 0.65) / (Math.PI / np);
        emitSprite(B, madd(c0, A, S * 0.04), A, R, R, pc, SPR.FLOWER + DISK, np + clamp(wd / 1.5, 0.05, 0.99),
          o.centerCol, clamp(o.center / Math.max(R, 1e-5), 0.12, 0.6), o.rnd, fxF, 0);
      }
    }
    kidsFruit();
    return;
  }

  // цветоложе (когда наливается плод, его закрывает плод — не рисуем)
  const recPx = recR * pxm;
  if (tubeH > 1e-5) {
    // трубка: плавная «ваза» от стебля к цветку, чешуйки черепицей рисует шейдер
    const tR = Math.max(recR * 0.62, rT * 1.15), T = tubeH;
    const prof = [[rT * 1.05, 0], [lerp(rT, tR, 0.7), T * 0.22], [tR, T * 0.55], [tR * 1.05, T * 0.85], [recR * 0.85, T + recH * 0.7],
      [recR * 0.9, T + recH], [recR * 0.5, T + recH * 1.08], [0, T + recH * 1.1]];
    B.mat(KIND.SOLID, o.rnd, [-2, 0, 0.1, 0]);
    emitLathe(B, c, A, nR, bR, recPx > 6 ? prof : [prof[0], prof[2], prof[4], prof[7]], ringSegs(recPx, err, 5, 14),
      t => mixC(o.sepalCol, o.petalBase, smooth(t * 1.2) * 0.75), fxF);
  } else if (fg < 0.3) {
    // цветоложе (когда наливается плод, его закрывает плод — не рисуем)
    B.mat(KIND.SOLID, o.rnd);
    emitLathe(B, c, A, nR, bR, recPx > 10
      ? [[rT, 0], [lerp(rT, recR * 0.6, 0.5), recH * 0.35], [recR * 0.85, recH * 0.8], [recR * 0.9, recH], [recR * 0.5, recH * 1.08], [0, recH * 1.1]]
      : [[rT, 0], [recR * 0.85, recH * 0.8], [recR * 0.55, recH * 1.06], [0, recH * 1.1]],
      ringSegs(recPx, err, 4, 14), () => o.sepalCol, fxF);
  }
  if (bud <= 0) return;

  // чашелистики
  for (const sp of o.sepals) {
    const O = azDir(nR, bR, sp.az);
    const phi = lerp(0.25, 1.85 + sp.angJ, smooth(op * 1.2));
    let d = norm(add(mul(A, Math.cos(phi)), mul(O, Math.sin(phi))));
    if (surfN) d = keepOut(d, surfN, 0.1);
    const len = S * o.sepalSize * sp.lenS * smooth(bud);
    if (len * pxm < 1.5) continue;
    const bend = lerp(-0.2, 0.3, op);
    emitBladeStrip(B, madd(madd(c0, O, recR * 0.75), A, -recH * 0.3 - tubeH * 0.08), d, norm(cross(A, O)), {
      rows: arcSegs(len * pxm, Math.abs(bend), err, 4), cols: len * 0.42 * pxm > 14 ? 3 : 2,
      len, wid: len * 0.42, bend, bendPow: 1.5, fold: 0.15, cup: 0.3, twist: sp.twist * op,
      fx: u => [fxF, u * o.sway * 0.4], rnd: o.rnd,
      color: u => mixC(scaleC(o.sepalCol, 0.9), o.sepalCol, u),
      sh: [Math.log(0.5) / Math.log(0.45), 1.4, 0, 0], sh2: [0, 2, 0, 4],
    });
  }

  // лепестки
  if (wi < 1) {
    const fall = 1 - smooth((wi - 0.55) / 0.45);
    const fringe = o.fringe > 0 ? Math.round(6 + 10 * o.width) + Math.min(0.99, o.fringe) : 0;
    for (const pt of o.petals) {
      const oo = grow(age, pt.open, o.openDur);
      const lenP = S * pt.lenS * smooth(bud) * lerp(0.62, 1, oo) * (1 - 0.45 * wi) * fall;
      const lenPx = lenP * pxm;
      if (lenPx < 1.2) continue;
      const phi = lerp(0.1, o.open * (pt.layer ? Math.pow(0.8, pt.layer) : 1) + pt.angJ, smooth(oo)) + wi * 0.8;
      const O = azDir(nR, bR, pt.az);
      let d = norm(add(mul(A, Math.cos(phi)), mul(O, Math.sin(phi))));
      if (surfN) d = keepOut(d, surfN, 0.12);
      const tint = (1 - oo) * 0.5;
      const bend = lerp(-0.45, o.curl, oo) + wi * 0.5;
      const widPx = lenP * o.width * pxm, cup = lerp(1.0, o.cup, oo);
      const rows = arcSegs(lenPx, Math.abs(bend) + Math.abs(pt.lateral * oo) + Math.abs(pt.twist * oo) * 0.5, err, 8);
      // объём: желобок по середине и выгнутое сечение — вблизи пятью столбцами вершин
      const crease = 0.08;
      const pcols = (cup + crease) * widPx > 2.5 * err && widPx > 8 ? (widPx > 40 ? 5 : 3) : 2;
      emitBladeStrip(B, madd(madd(c0, O, recR * 0.45), A, pt.layer * 0.01 * (S / 0.36)), d, norm(cross(A, O)), {
        rows: pcols === 5 ? Math.max(rows, 3) : rows, cols: pcols,
        len: lenP, wid: lenP * o.width, bend, bendPow: 1.4,
        lateral: pt.lateral * oo, twist: pt.twist * oo, asym: pt.asym,
        fold: crease, cup, curl: 0, wave: rows >= 5 ? o.ruffle * 0.2 * oo : 0, waveFreq: 9, wavePhase: pt.phase,
        fx: u => [fxF, u * o.sway * 0.6], rnd: o.rnd,
        color: u => {
          let col = mixC(o.petalBase, o.petal, smooth(u * 2.2));
          col = mixC(col, o.petalTip, smooth((u - 0.45) * 2));
          col = mixC(col, o.sepalCol, tint * (1 - u * 0.6));
          return wi > 0 ? mixC(col, WITHERED, wi * 0.6) : col;
        },
        sh: [o.shapeA, o.shapeB, fringe, 0], sh2: [o.notch, 2 + Math.min(0.99, o.ruffle), 0, 5 + Math.min(0.99, o.veins)],
      });
    }
  }

  // серединка (пока не начал наливаться плод)
  const cr = o.center * smooth(op) * (1 - 0.5 * wi) * (1 - smooth(fg * 3));
  if (cr * pxm > PX.min) {
    const K = clamp(Math.round(Math.sqrt(cr * pxm / 2)), 2, 5);
    const prof = [];
    for (let q = 0; q <= K; q++) { const a = q / K * Math.PI / 2; prof.push([cr * Math.cos(a), cr * o.centerHeight * Math.sin(a)]); }
    const light = mixC(o.centerCol, [1, 0.97, 0.9], 0.25);
    B.mat(KIND.SOLID, o.rnd, [-1, 0, 0.15, 0]);           // -1: шейдер рисует цветочки серединки бугорками
    emitLathe(B, madd(c0, A, -cr * 0.05), A, nR, bR, prof, ringSegs(cr * pxm, err, 4, 14), t => mixC(o.centerCol, light, t * 0.8), fxF);
  }
  kidsFruit();
}

// ---------- плод, ягода, зерно, колосок ----------
function buildFruit(ctx, o, base, dir, fxBase) {
  const { age, B, pxm, err } = ctx;
  const g = grow(age, o.birth, o.dur);
  const R = o.size * Math.pow(g, 0.9);
  if (R < 1e-4) return;
  B.part = o.pi;
  const rip = grow(age, o.ripenStart, o.ripenDur);
  let F = turnToward(dir, DOWN, o.hang * smooth(g));
  F = rot(F, perp(F), o.tilt * g);
  const fxF = fxBase + o.stalk * o.sway * 2;
  let top = base;
  const sl = o.stalk * smooth(g * 2);
  if (sl > 1e-4 && (ctx.measure || sl * pxm >= 8)) {
    const end = madd(base, F, sl);
    const { cs, ts } = hermiteCurve(ctx, base, mul(dir, sl), end, mul(F, sl), 3);
    const sr = Math.max(0.0012, R * 0.07);
    thinTube(ctx, cs, ts, perp(dir), cs.map((_, k) => sr * (1.1 - 0.2 * k / (cs.length - 1))), o.stalkCol,
      cs.map((_, k) => lerp(fxBase, fxF, k / (cs.length - 1))), o.rnd, false);
    top = end;
  }
  const col = mixC(o.unripe, o.ripe, clamp01(rip * 1.15 - 0.08));
  const spike = o.grains > 1 || o.awn > 0;
  if (ctx.measure) {
    const H = spike ? 2 * R * o.elong * (1 + o.awn) : 2 * R * o.elong;
    B.grow(madd(top, F, H / 2), Math.max(R * 1.5, H / 2));
    return;
  }
  // колосок: зёрна веером и ости — одна карточка, которая поворачивается к камере вокруг своей оси
  if (spike) {
    const nG = Math.max(1, o.grains), gl = 2 * R * o.elong, awnL = o.awn * gl * smooth(g * 1.2);
    const H = gl + awnL, halfW = R / (0.36 + 0.12 / nG);
    if (Math.max(halfW, H / 2) * pxm < PX.min) return;
    emitSprite(B, madd(top, F, H / 2), F, halfW, H / 2, col, SPR.GRAIN + AXIAL, nG + Math.min(0.9, awnL / H), o.awnCol, 0, o.rnd, fxF, 0);
    return;
  }
  const Rpx = R * pxm;
  if (Rpx < PX.min) return;
  const nF = perp(F), bF = cross(F, nF);
  // плод без острого носика — эллипсоид-импостер: 2 треугольника при любом размере
  if (o.point < 0.25) {
    const H = R * o.elong;
    const lobes = o.lobes > 0 && Rpx * o.lobeDepth > 0.5 ? o.lobes + clamp(o.lobeDepth, 0.01, 0.99) : 0;
    emitImpostor(B, madd(top, F, H), F, R * o.squash, H,
      mixC(o.unripe, o.ripe, clamp01(rip * 1.15 - 0.15)), mixC(o.unripe, o.ripe, clamp01(rip * 1.15)),
      lobes, o.dent, o.gloss, o.rnd, fxF, 0);
    calyx(ctx, o, top, F, nF, bF, R, g, fxF);
    return;
  }
  // мелкий заострённый плод — карточка
  if (Rpx < PX.fruitSprite) {
    const hh = R * o.elong;
    emitSprite(B, madd(top, F, hh), F, R * o.squash, hh, col, SPR.BERRY + AXIAL, 0, scaleC(col, 1.2), o.gloss, o.rnd, fxF, 0);
    return;
  }

  // тело плода: вращение профиля с долями; детализация — по размеру на экране
  const ring = ringSegs(Rpx, err, 5, 20);
  const rows = clamp(Math.ceil(ring / 2), 3, 10) + 1;
  let segsN = ring;
  if (o.lobes > 0 && Rpx * o.lobeDepth > err) segsN = Math.max(segsN, o.lobes * (Rpx * o.lobeDepth > 6 ? 4 : 2));
  const G = [], centers = [], poleN = [], lobeF = [];
  const mid = madd(top, F, R * o.elong);
  for (let r = 0; r < rows; r++) {
    const th = r / (rows - 1) * Math.PI, st = Math.sin(th), ct = Math.cos(th);
    let h = R * o.elong * (1 - ct);
    let rr = R * st * o.squash;
    h += o.dent * R * 0.32 * (1 - smooth(th / 0.9));
    if (o.point) { const pt = smooth((th - 1.4) / 1.6); rr *= 1 - o.point * 0.55 * pt; h += o.point * R * 0.6 * pt * pt; }
    const cc = madd(top, F, h);
    centers.push(mid);
    poleN.push(r === 0 ? mul(F, -1) : F);
    for (let s = 0; s < segsN; s++) {
      const ph = s / segsN * TAU;
      const lf = o.lobes ? 1 - Math.pow(Math.abs(Math.cos(o.lobes * ph / 2 + o.lobePhase)), 0.6) : 0;
      lobeF.push(lf);
      G.push(madd(cc, add(mul(nF, Math.cos(ph)), mul(bF, Math.sin(ph))), rr * (1 - o.lobeDepth * lf * Math.pow(st, 0.6))));
    }
  }
  B.mat(KIND.SOLID, o.rnd, [0, 0, o.gloss, 0]);
  emitRevolve(B, G, rows, segsN, centers, poleN, (r, s) => {
    const tpos = r / (rows - 1);
    const c = mixC(o.unripe, o.ripe, clamp01(rip * 1.15 - (1 - tpos) * 0.15));
    return scaleC(c, 1 - 0.1 * lobeF[r * segsN + s] * o.lobeDepth * 3);
  }, () => [fxF, 0]);

  calyx(ctx, o, top, F, nF, bF, R, g, fxF);
}
// чашечка сверху — звёздочка из узких чашелистиков
function calyx(ctx, o, top, F, nF, bF, R, g, fxF) {
  if (!(o.calyx > 0 && o.calyxSize > 0)) return;
  const { B, pxm, err } = ctx;
  const up = mul(F, -1);
  for (let i = 0; i < o.calyx; i++) {
    const O = azDir(nF, bF, o.calyxRot + i / o.calyx * TAU);
    const d = rot(up, norm(cross(up, O), perp(up)), 1.65);
    const len = R * o.calyxSize * 1.2 * smooth(g * 1.5);
    if (len * pxm < 1.5) continue;
    emitBladeStrip(B, madd(top, F, R * 0.04), d, norm(cross(up, O)), {
      rows: arcSegs(len * pxm, 0.9, err, 3), cols: 2, len, wid: len * 0.3, bend: 0.75, bendPow: 1.3, fold: 0.1,
      fx: () => [fxF, 0], rnd: o.rnd, color: u => mixC(scaleC(o.stalkCol, 0.85), o.stalkCol, u),
      sh: [Math.log(0.5) / Math.log(0.3), 1.5, 0, 0], sh2: [0, 0, 0, 0.3],
    });
  }
}

// ---------- колючки ----------
function buildSpines(ctx, o, surfP, N, A, fxBase) {
  const { age, B } = ctx;
  const g = grow(age, o.birth, o.dur);
  if (g <= 0) return;
  B.part = o.pi;
  const sg = smooth(g);
  if (ctx.measure) { B.grow(surfP, o.length * sg * 1.25); return; }
  const mode = spineMode(ctx, o);
  if (mode === 'none') return;
  const T1 = norm(sub(A, mul(N, dot(A, N))), perp(N)), T2 = cross(N, T1);
  const ra = (o.length * 0.12 + 0.002) * o.areole * sg;
  if (mode === 'needles') {
    // опушка — диск на карточке; каждая игла — узкая карточка вдоль себя
    if (ra > 1e-4) emitSprite(B, madd(surfP, N, ra * 0.3), N, ra, ra, o.areoleCol, SPR.STAR + DISK, 0, o.areoleCol, 0.95, o.rnd, fxBase, 0);
    for (const sp of o.spines) {
      const st = Math.sin(sp.theta), ct = Math.cos(sp.theta);
      const d = norm(add(mul(N, ct), mul(add(mul(T1, Math.cos(sp.phi)), mul(T2, Math.sin(sp.phi))), st)));
      const len = o.length * sp.lenS * sg;
      emitSprite(B, madd(surfP, d, len / 2), d, o.thick * Math.max(0.4, sg), len / 2, o.col, SPR.NEEDLE + AXIAL, 0, o.tipCol, 0, o.rnd, fxBase, 0);
    }
    return;
  }
  // звёздочка: все боковые иглы и опушка — на одной карточке поверх тела
  let spread = 0, central = null;
  for (const sp of o.spines) { if (sp.theta < 0.3) central = sp; else spread = Math.max(spread, sp.theta); }
  const Rs = o.length * sg * Math.max(0.45, Math.sin(spread || 0.7)) * 1.05;
  const radial = o.spines.length - (central ? 1 : 0);
  emitSprite(B, madd(surfP, N, o.length * sg * 0.12), N, Rs, Rs, o.col, SPR.STAR + DISK, Math.max(1, radial), o.tipCol,
    ra > 0 ? clamp(ra / Rs, 0.08, 0.35) : 0, o.rnd, fxBase, 0);
  if (central && o.length * central.lenS * sg * ctx.pxm >= PX.star * 1.6) {
    const len = o.length * central.lenS * sg;
    const d = norm(add(mul(N, Math.cos(central.theta)), mul(T1, Math.sin(central.theta))));
    emitSprite(B, madd(surfP, d, len / 2), d, o.thick * 0.8, len / 2, o.col, SPR.NEEDLE + AXIAL, 0, o.tipCol, 0, o.rnd, fxBase, 0);
  }
}
