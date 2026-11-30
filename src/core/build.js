// ============================================================================
//  Plant Forge · сборка геометрии под возраст растения
//
//  buildMesh(instance, ageDays, { lod }) → MeshBuilder
//  Всё, что зависит от случая, уже решено в compile.js; здесь только формы.
//  Каждый орган появляется строго с нуля и растёт плавно.
// ============================================================================
import {
  UP, DOWN, TAU, add, sub, mul, madd, dot, cross, norm, perp, rot, turnToward, azDir, hermite,
  mixC, scaleC, clamp, clamp01, smooth, lerp, grow, evalCurve, srgbToLinear, hexToRgb,
} from './math.js';
import { MeshBuilder, ribShape, emitTube, emitBlade, emitRevolve, emitLathe, emitCone } from './mesh.js';

// уровни детализации: 0 — близко, 1 — средне, 2 — далеко
export const LODS = [
  { name: 'высокая', radial: 10, perInternode: 5, ribRes: 4, leafNu: 14, leafNv: 4, petalNu: 11, petalNv: 4, sepalNu: 6, sepalNv: 2,
    petiole: 4, petioleRadial: 7, lathe: 14, fruitRings: 14, capRings: 4, spineSegs: 4, thick: true, spines: true, areoles: true },
  { name: 'средняя', radial: 8, perInternode: 4, ribRes: 3, leafNu: 10, leafNv: 3, petalNu: 9, petalNv: 3, sepalNu: 5, sepalNv: 2,
    petiole: 3, petioleRadial: 6, lathe: 11, fruitRings: 10, capRings: 3, spineSegs: 3, thick: true, spines: true, areoles: false },
  { name: 'низкая', radial: 5, perInternode: 3, ribRes: 2, leafNu: 6, leafNv: 2, petalNu: 5, petalNv: 2, sepalNu: 3, sepalNv: 1,
    petiole: 2, petioleRadial: 4, lathe: 7, fruitRings: 6, capRings: 2, spineSegs: 3, thick: false, spines: false, areoles: false },
];

const SEED_COL = srgbToLinear(hexToRgb('#a8875f'));
const WITHERED = srgbToLinear(hexToRgb('#8a7458'));

export function buildMesh(inst, ageDays, opts = {}) {
  const B = opts.builder || new MeshBuilder();
  B.clear();
  const Q = LODS[clamp(opts.lod | 0, 0, LODS.length - 1)];
  const ctx = { age: ageDays, Q, B };
  // семечко: лежит, пока не поднимется росток, потом уходит в землю
  const sprout = inst.root.birth;
  const seedS = 1 - smooth((ageDays - sprout - 0.15) / 0.5);
  if (seedS > 0.01) {
    B.part = 0;
    const prof = [];
    for (let k = 0; k <= 6; k++) {
      const a = -Math.PI / 2 + k / 6 * Math.PI;
      prof.push([0.055 * Math.cos(a) * seedS, 0.035 * Math.sin(a) * seedS + 0.012 * seedS]);
    }
    emitLathe(B, [0, 0, 0], UP, [1, 0, 0], [0, 0, 1], prof, Q.lathe, () => SEED_COL, 0);
  }
  buildAxis(ctx, inst.root, [0, -0.03, 0], UP, [1, 0, 0], 0, 0);
  return B;
}

// ---------- ось: стебель / ветка / ствол / тело кактуса ----------
function buildAxis(ctx, o, P0, d0, n0, rMax, fxBase) {
  const { age, Q, B } = ctx;
  if (age <= o.birth) return;
  B.part = o.pi;
  const n = o.n, segs = o.segs;

  // направления междоузлий: изгиб + тяга вверх/вниз + неровность + поникание молодой верхушки
  const bendDir = [Math.cos(o.bendAz), 0, Math.sin(o.bendAz)];
  const bPerp = norm(sub(bendDir, mul(d0, dot(bendDir, d0))), perp(d0));
  const k = norm(cross(d0, bPerp), perp(d0));
  const gT = o.gravity >= 0 ? UP : DOWN, gA = Math.abs(o.gravity) * 0.5 / Math.sqrt(n);
  const ls = new Array(n), dirs = new Array(n);
  let m = 0, cur = 0, d = d0;
  for (let i = 0; i < n; i++) {
    const sg = segs[i];
    const g = grow(age, sg.birth, sg.dur), born = age > sg.birth;
    if (born) m = i + 1;
    ls[i] = sg.len * g; cur += ls[i];
    const s = (i + 0.5) / n;
    d = rot(d, k, o.curvature / n * (0.5 + s) + (born ? (1 - g) * o.nod : 0));
    if (gA > 0) d = turnToward(d, gT, gA);
    d = rot(d, sg.wobAxis, sg.wobAng);
    dirs[i] = d;
  }
  if (m === 0) return;

  // гладкая кривая через узлы
  const S = Q.perInternode;
  const pts = [P0];
  for (let i = 0; i < m; i++) pts.push(madd(pts[i], dirs[i], Math.max(ls[i], 1e-5)));
  const cs = [], ts = [], arcs = [];
  let arc = 0;
  for (let i = 0; i < m; i++) {
    const L = Math.max(ls[i], 1e-5);
    const t0 = mul(norm(add(i > 0 ? dirs[i - 1] : d0, dirs[i])), L);
    const t1 = mul(i + 1 < m ? norm(add(dirs[i], dirs[i + 1])) : dirs[i], L);
    for (let q = i === 0 ? 0 : 1; q <= S; q++) {
      const [pos, tan] = hermite(pts[i], t0, pts[i + 1], t1, q / S);
      cs.push(pos); ts.push(norm(tan, dirs[i])); arcs.push(arc + q / S * L);
    }
    arc += L;
  }
  const ns = [], bs = [];
  let nn = n0;
  for (let j = 0; j < cs.length; j++) {
    nn = norm(sub(nn, mul(ts[j], dot(nn, ts[j]))), perp(ts[j]));
    ns.push(nn); bs.push(cross(ts[j], nn));
  }

  // толщина: с нуля, не толще родителя, утолщения в узлах, профиль, расширение у основания
  const sp = smooth(cur / o.finalLen);
  const emerge = smooth((age - o.birth) / Math.max(0.05, segs[0].dur * 0.7));
  let r0 = o.radius * lerp(0.25, 1, sp) * emerge;
  if (rMax) r0 = Math.min(r0, rMax * 0.68);
  const r1 = Math.min(o.radius * o.tip * lerp(0.6, 1, sp) * emerge, r0 * Math.max(1, o.tip));
  const swell = new Array(n + 1).fill(0);
  for (const kd of o.kids) {
    if (kd.frac === 1 && kd.seg + 1 < n && age > kd.o.birth) swell[kd.seg + 1] = Math.max(swell[kd.seg + 1], grow(age, kd.o.birth, kd.o.dur || kd.o.budDur || 0.5));
  }
  const bump = [1, 0.4, 0.1];
  const youngLen = Math.max(0.02, Math.min(0.3, o.finalLen * 0.25));
  const rads = [], cols = [], fx = [];
  for (let j = 0; j < cs.length; j++) {
    const f = 1 - arcs[j] / Math.max(arc, 1e-5);
    let r = r1 + (r0 - r1) * Math.pow(f, 0.8);
    if (o.profile && o.profile.length) r *= Math.max(0.02, evalCurve(o.profile, 1 - f));
    const ni = Math.round(j / S), dj = Math.abs(j - ni * S);
    if (dj < bump.length && ni < swell.length) r *= 1 + swell[ni] * bump[dj] * o.swell;
    if (o.flare) r *= 1 + o.flare * Math.exp(-arcs[j] / Math.max(0.01, o.radius * 1.2));
    rads.push(r);
    let c = mixC(o.colBase, o.col, smooth(arcs[j] / o.finalLen * 3));
    c = mixC(c, o.colYoung, smooth(1 - (arc - arcs[j]) / youngLen) * 0.45);
    cols.push(c);
    fx.push(fxBase + arcs[j] * o.sway * 0.9);
  }
  let radial = o.ribs > 0 ? Math.max(Q.radial, o.ribs * Q.ribRes) : Q.radial;
  if (r0 > 0.08) radial = Math.max(radial, Math.round(Q.radial * Math.min(2, r0 / 0.05)));
  const capH = rads[rads.length - 1] * (0.35 + 0.75 * o.cap);
  emitTube(B, { cs, ts, ns, bs, rads, cols, fx }, radial, o.ribs, o.ribDepth, o.ribPhase, capH, Q.capRings);

  // дети
  const sampleAt = (seg, frac) => {
    const x = clamp(seg * S + frac * S, 0, cs.length - 1);
    const i0 = Math.floor(x), i1 = Math.min(i0 + 1, cs.length - 1), t = x - i0;
    const p = add(mul(cs[i0], 1 - t), mul(cs[i1], t));
    const tg = norm(add(mul(ts[i0], 1 - t), mul(ts[i1], t)), ts[i0]);
    let nv = add(mul(ns[i0], 1 - t), mul(ns[i1], t));
    nv = norm(sub(nv, mul(tg, dot(nv, tg))), perp(tg));
    return { p, t: tg, n: nv, b: cross(tg, nv), r: lerp(rads[i0], rads[i1], t), fx: lerp(fx[i0], fx[i1], t) };
  };
  for (const kd of o.kids) {
    if (kd.seg >= m || age <= kd.o.birth) continue;
    const at = sampleAt(kd.seg, kd.frac);
    const A = at.t, O = azDir(at.n, at.b, kd.az);
    const sr = at.r * ribShape(kd.az, o.ribs, o.ribDepth, o.ribPhase)[0];
    const dir = rot(A, norm(cross(A, O), perp(A)), kd.angle);
    const atTip = kd.seg === n - 1 && kd.frac === 1;
    switch (kd.o.kind) {
      case 'axis': buildAxis(ctx, kd.o, madd(at.p, O, sr * 0.15), dir, O, at.r, at.fx); break;
      case 'leaf': buildLeaf(ctx, kd.o, at.p, sr, A, O, kd.angle, at.fx); break;
      case 'flower': {
        const rT = Math.min(atTip ? at.r : at.r * 0.5, kd.o.size * 0.1 + 0.004);
        buildFlower(ctx, kd.o, atTip && kd.angle < 0.2 ? at.p : madd(at.p, O, sr * 0.8), dir, rT, at.fx); break;
      }
      case 'fruit': buildFruit(ctx, kd.o, madd(at.p, O, sr * 0.9), dir, at.fx); break;
      case 'spines': buildSpines(ctx, kd.o, madd(at.p, O, sr), dir, A, at.fx); break;
    }
  }
}

// ---------- лист ----------
function buildLeaf(ctx, o, nodeP, stemR, A, O, angle, fxBase) {
  const { age, Q, B } = ctx;
  const g = grow(age, o.birth, o.dur);
  const total = o.length * Math.pow(g, 0.85);
  if (total < 1e-4) return;
  B.part = o.pi;
  const phi = lerp(0.2, angle + o.angJ, smooth(g * 1.15));
  const dir = norm(add(mul(A, Math.cos(phi)), mul(O, Math.sin(phi))));
  const side0 = norm(cross(A, O), perp(dir));
  const pl = total * o.petiole;
  const pr = Math.min(o.petioleWidth, stemR * 0.42) * Math.sqrt(g);
  const start = madd(nodeP, O, stemR * 0.4);
  let bladeStart = start;
  if (pl > 1e-4 && pr > 1e-5) {
    // черешок выходит из стебля почти вдоль него и плавно отгибается к листу
    const pEnd = madd(start, dir, pl + stemR * 0.6);
    const span = Math.hypot(...sub(pEnd, start));
    const tS = mul(norm(add(mul(A, 0.55), mul(dir, 0.45))), span), tE = mul(dir, span);
    const cs = [], ts = [], ns = [], bs = [], rads = [], cols = [], fx = [];
    const pc = mixC(o.col, o.light, 0.45);
    let nn = side0;
    const pRings = pl < 0.03 ? 2 : Q.petiole, pRadial = pr < 0.005 ? 4 : Q.petioleRadial;
    for (let k = 0; k <= pRings; k++) {
      const f = k / pRings;
      const [p, t] = hermite(start, tS, pEnd, tE, f);
      const T = norm(t, dir);
      nn = norm(sub(nn, mul(T, dot(nn, T))), perp(T));
      cs.push(p); ts.push(T); ns.push(nn); bs.push(cross(T, nn));
      rads.push(pr * (0.9 + 0.9 * Math.pow(1 - f, 3)));
      cols.push(pc); fx.push(fxBase + f * pl * o.sway * 0.3);
    }
    emitTube(B, { cs, ts, ns, bs, rads, cols, fx }, pRadial, 0, 0, 0, pr * 0.7, 2);
    bladeStart = pEnd;
  }
  const bl = Math.max(1e-4, total - pl);
  const wid = bl * o.width * lerp(0.35, 1, smooth(g));
  const round = clamp((o.thickness - 0.06) / 0.14, 0, 1);
  const thick = (Q.thick || round > 0.3) ? o.thickness * 2 * wid : 0;
  const nu = clamp(Math.round(Q.leafNu * Math.sqrt(bl / 0.5)), 3, Math.round(Q.leafNu * 1.6));
  const nv = clamp(Math.round(Q.leafNv * Math.sqrt(wid / 0.12)), 1, Q.leafNv);
  const young = clamp01((1 - g) * 0.8 + o.tint);
  const baseCol = mixC(o.col, o.young, young), edgeCol = scaleC(baseCol, 0.86);
  const tipA = o.tipAmount;
  emitBlade(B, bladeStart, dir, side0, {
    len: bl, wid, nu, nv, shapeA: o.shapeA, shapeB: o.shapeB,
    bend: o.droop * smooth(g), bendPow: 1.6,
    lateral: o.lateral * g, twist: o.twist * g, asym: o.asym,
    fold: lerp(1.3, o.fold, smooth(g * 1.1)) * (1 - round * 0.7), cup: 0, curl: o.curl * smooth(g),
    wave: o.wave * 0.6 * smooth(g), waveFreq: 14, wavePhase: o.phase,
    thick, baseThick: pr * 1.5, round,
    fx: u => [fxBase + (pl + u * bl) * o.sway * 0.3, u * o.sway],
    color: (u, v, under) => {
      const av = Math.abs(v);
      const vein = Math.pow(1 - av, 5) * 0.55 * (1 - u * 0.5) * (1 - round);
      let c = mixC(baseCol, o.light, vein);
      c = mixC(c, o.light, (1 - u) * 0.12);
      c = mixC(c, edgeCol, av * av * av * 0.3);
      if (tipA > 0) c = mixC(c, o.tipCol, smooth((u - (1 - tipA)) / Math.max(0.05, tipA)) * (0.55 + 0.45 * av));
      return under ? mixC(c, o.light, 0.35) : c;
    },
  });
}

// ---------- цветок ----------
function buildFlower(ctx, o, base, dir, rTip, fxBase) {
  const { age, Q, B } = ctx;
  if (age <= o.birth) return;
  B.part = o.pi;
  const bud = grow(age, o.birth, o.budDur);
  const op = grow(age, o.openStart, o.openDur);
  const wi = isFinite(o.witherStart) ? grow(age, o.witherStart, o.witherDur) : 0;
  // когда наливается плод, головка цветка клонится под его весом
  let fg = 0, hang = 0;
  for (const kd of o.kids) if (age > kd.o.birth) { fg = Math.max(fg, grow(age, kd.o.birth, kd.o.dur)); hang = Math.max(hang, kd.o.hang || 0); }
  const A = fg > 0 ? turnToward(dir, DOWN, hang * smooth(fg) * 0.85) : dir;
  const nR = perp(A), bR = cross(A, nR);
  const S = o.size;
  const recR = lerp(rTip, o.center * lerp(0.8, 1, op) + rTip * 0.3, smooth(bud));
  const recH = 0.07 * (S / 0.36) * smooth(bud) + 0.004 * smooth(bud);
  const fxF = fxBase;
  emitLathe(B, base, A, nR, bR,
    [[rTip, 0], [lerp(rTip, recR * 0.6, 0.5), recH * 0.35], [recR * 0.85, recH * 0.8], [recR * 0.9, recH],
      [recR * 0.5, recH * 1.08], [0, recH * 1.1]], Q.lathe, () => o.sepalCol, fxF);
  if (bud <= 0) return;
  const c0 = madd(base, A, recH);

  // чашелистики
  for (const sp of o.sepals) {
    const O = azDir(nR, bR, sp.az);
    const phi = lerp(0.25, 1.85 + sp.angJ, smooth(op * 1.2));
    const d = norm(add(mul(A, Math.cos(phi)), mul(O, Math.sin(phi))));
    const len = S * o.sepalSize * sp.lenS * smooth(bud);
    if (len < 1e-4) continue;
    emitBlade(B, madd(madd(c0, O, recR * 0.75), A, -recH * 0.3), d, norm(cross(A, O)), {
      len, wid: len * 0.42, nu: Q.sepalNu, nv: Q.sepalNv, shapeA: 0.85, shapeB: 1.4,
      bend: lerp(-0.2, 0.3, op), bendPow: 1.5, fold: 0.15, cup: 0.3, curl: 0, twist: sp.twist * op,
      thick: Q.thick ? len * 0.05 : 0,
      fx: u => [fxF, u * o.sway * 0.4],
      color: (u, v, under) => under ? mixC(o.sepalCol, scaleC(o.sepalCol, 1.25), 0.5) : mixC(scaleC(o.sepalCol, 0.9), o.sepalCol, u),
    });
  }

  // лепестки
  if (wi < 1) {
    const nuP = clamp(Math.round(Q.petalNu * Math.sqrt(S / 0.36)), 3, Math.round(Q.petalNu * 1.4));
    const nvP = clamp(Math.round(Q.petalNv * Math.sqrt(S * o.width / 0.2)), 1, Q.petalNv);
    const fall = 1 - smooth((wi - 0.55) / 0.45);
    for (const pt of o.petals) {
      const oo = grow(age, pt.open, o.openDur);
      const lenP = S * pt.lenS * smooth(bud) * lerp(0.62, 1, oo) * (1 - 0.45 * wi) * fall;
      if (lenP < 1e-4) continue;
      const phi = lerp(0.1, o.open * (pt.layer ? Math.pow(0.8, pt.layer) : 1) + pt.angJ, smooth(oo)) + wi * 0.8;
      const O = azDir(nR, bR, pt.az);
      const d = norm(add(mul(A, Math.cos(phi)), mul(O, Math.sin(phi))));
      const tint = (1 - oo) * 0.5;
      emitBlade(B, madd(madd(c0, O, recR * 0.45), A, pt.layer * 0.01 * (S / 0.36)), d, norm(cross(A, O)), {
        len: lenP, wid: lenP * o.width, nu: nuP, nv: nvP, shapeA: o.shapeA, shapeB: o.shapeB,
        bend: lerp(-0.45, o.curl, oo) + wi * 0.5, bendPow: 1.4,
        lateral: pt.lateral * oo, twist: pt.twist * oo, asym: pt.asym,
        fold: 0, cup: lerp(1.0, o.cup, oo), curl: 0,
        wave: o.ruffle * 0.2 * oo, waveFreq: 9, wavePhase: pt.phase,
        thick: Q.thick ? lenP * 0.022 : 0,
        fx: u => [fxF, u * o.sway * 0.6],
        color: (u, v, under) => {
          let c = mixC(o.petalBase, o.petal, smooth(u * 2.2));
          c = mixC(c, o.petalTip, smooth((u - 0.45) * 2));
          c = mixC(c, o.petalBase, Math.pow(1 - Math.abs(v), 6) * 0.25 * (1 - u));
          if (under) c = mixC(c, o.petalTip, 0.3);
          c = mixC(c, o.sepalCol, tint * (1 - u * 0.6));
          return wi > 0 ? mixC(c, WITHERED, wi * 0.6) : c;
        },
      });
    }
  }

  // серединка (пока не начал наливаться плод)
  const cr = o.center * smooth(op) * (1 - 0.5 * wi) * (1 - smooth(fg * 3));
  if (cr > 1e-4) {
    const prof = [], K = Math.max(3, Math.round(Q.lathe / 2.5));
    for (let k = 0; k <= K; k++) {
      const a = k / K * Math.PI / 2;
      prof.push([cr * Math.cos(a), cr * o.centerHeight * Math.sin(a)]);
    }
    const light = mixC(o.centerCol, [1, 0.97, 0.9], 0.25);
    emitLathe(B, madd(c0, A, -cr * 0.05), A, nR, bR, prof, Q.lathe, t => mixC(o.centerCol, light, t * 0.8), fxF);
  }

  // плоды из центра
  for (const kd of o.kids) {
    if (age <= kd.o.birth) continue;
    const O = azDir(nR, bR, kd.az);
    const d = rot(A, norm(cross(A, O), perp(A)), kd.angle);
    if (kd.o.kind === 'fruit') buildFruit(ctx, kd.o, c0, d, fxF);
  }
}

// ---------- плод ----------
function buildFruit(ctx, o, base, dir, fxBase) {
  const { age, Q, B } = ctx;
  const g = grow(age, o.birth, o.dur);
  const R = o.size * Math.pow(g, 0.9);
  if (R < 1e-4) return;
  B.part = o.pi;
  const rip = grow(age, o.ripenStart, o.ripenDur);
  let F = turnToward(dir, DOWN, o.hang * smooth(g));
  F = rot(F, perp(F), o.tilt * g);
  const fxF = fxBase + o.stalk * o.sway * 2;

  // плодоножка
  let top = base;
  const sl = o.stalk * smooth(g * 2);
  if (sl > 1e-4) {
    const end = madd(base, F, sl);
    const cs = [], ts = [], ns = [], bs = [], rads = [], cols = [], fx = [];
    const sr = Math.max(0.0015, R * 0.07);
    let nn = perp(dir);
    for (let k = 0; k <= 3; k++) {
      const [p, t] = hermite(base, mul(dir, sl), end, mul(F, sl), k / 3);
      const T = norm(t, F);
      nn = norm(sub(nn, mul(T, dot(nn, T))), perp(T));
      cs.push(p); ts.push(T); ns.push(nn); bs.push(cross(T, nn));
      rads.push(sr * (1.1 - 0.2 * k / 3)); cols.push(o.stalkCol); fx.push(lerp(fxBase, fxF, k / 3));
    }
    emitTube(B, { cs, ts, ns, bs, rads, cols, fx }, Math.max(4, Q.petioleRadial - 2), 0, 0, 0, 0, 0);
    top = end;
  }

  // тело плода: вращение профиля с долями
  // детализация по размеру: мелкие зёрна и ягоды не тратят полигоны
  const kS = Math.sqrt(Math.min(1, o.size / 0.04));
  const rows = clamp(Math.round(Q.fruitRings * kS), 4, Q.fruitRings) + 1;
  const segsN = clamp(Math.round(Q.lathe * kS), 5, Q.lathe) + (o.lobes > 0 ? o.lobes * 2 : 0);
  const nF = perp(F), bF = cross(F, nF);
  const G = [], centers = [], poleN = [], lobeF = [];
  const mid = madd(top, F, R * o.elong);
  for (let r = 0; r < rows; r++) {
    const th = r / (rows - 1) * Math.PI, st = Math.sin(th), ct = Math.cos(th);
    let h = R * o.elong * (1 - ct);
    let rr = R * st * o.squash;
    h += o.dent * R * 0.32 * (1 - smooth(th / 0.9));
    if (o.point) { const pt = smooth((th - 1.4) / 1.6); rr *= 1 - o.point * 0.55 * pt; h += o.point * R * 0.6 * pt * pt; }
    const c = madd(top, F, h);
    centers.push(mid);
    poleN.push(r === 0 ? mul(F, -1) : F);
    for (let s = 0; s < segsN; s++) {
      const ph = s / segsN * TAU;
      const lf = o.lobes ? 1 - Math.pow(Math.abs(Math.cos(o.lobes * ph / 2 + o.lobePhase)), 0.6) : 0;
      const lobe = 1 - o.lobeDepth * lf * Math.pow(st, 0.6);
      lobeF.push(lf);
      G.push(madd(c, add(mul(nF, Math.cos(ph)), mul(bF, Math.sin(ph))), rr * lobe));
    }
  }
  emitRevolve(B, G, rows, segsN, centers, poleN, (r, s) => {
    const tpos = r / (rows - 1);
    let c = mixC(o.unripe, o.ripe, clamp01(rip * 1.15 - (1 - tpos) * 0.15));
    return scaleC(c, 1 - 0.1 * lobeF[r * segsN + s] * o.lobeDepth * 3);
  }, () => [fxF, 0]);

  // чашечка сверху
  if (o.calyx > 0 && o.calyxSize > 0) {
    const up = mul(F, -1);
    for (let i = 0; i < o.calyx; i++) {
      const O = azDir(nF, bF, o.calyxRot + i / o.calyx * TAU);
      const d = rot(up, norm(cross(up, O), perp(up)), 1.65);
      const len = R * o.calyxSize * 1.2 * smooth(g * 1.5);
      if (len < 1e-4) continue;
      emitBlade(B, madd(top, F, R * 0.04), d, norm(cross(up, O)), {
        len, wid: len * 0.28, nu: clamp(Math.round(Q.sepalNu * kS), 2, Q.sepalNu), nv: 1, shapeA: 0.8, shapeB: 1.4,
        bend: 0.55, bendPow: 1.3, fold: 0.1, cup: 0.2, thick: Q.thick ? len * 0.06 : 0,
        fx: () => [fxF, 0],
        color: (u, v, under) => under ? scaleC(o.stalkCol, 1.15) : mixC(scaleC(o.stalkCol, 0.85), o.stalkCol, u),
      });
    }
  }
}

// ---------- колючки ----------
function buildSpines(ctx, o, surfP, N, A, fxBase) {
  const { age, Q, B } = ctx;
  if (!Q.spines) return;
  const g = grow(age, o.birth, o.dur);
  if (g <= 0) return;
  B.part = o.pi;
  const T1 = norm(sub(A, mul(N, dot(A, N))), perp(N)), T2 = cross(N, T1);
  if (Q.areoles && o.areole > 0) {
    const ra = (o.length * 0.12 + 0.002) * o.areole * smooth(g);
    if (ra > 1e-4) emitLathe(B, madd(surfP, N, -ra * 0.3), N, T1, T2,
      [[ra, 0], [ra * 0.8, ra * 0.45], [0, ra * 0.6]], 6, () => o.areoleCol, fxBase);
  }
  for (const sp of o.spines) {
    const st = Math.sin(sp.theta), ct = Math.cos(sp.theta);
    const d = norm(add(mul(N, ct), mul(add(mul(T1, Math.cos(sp.phi)), mul(T2, Math.sin(sp.phi))), st)));
    const len = o.length * sp.lenS * smooth(g);
    if (len < 1e-4) continue;
    emitCone(B, surfP, d, len, o.thick * Math.max(0.3, smooth(g)), Q.spineSegs, o.col, o.tipCol, fxBase);
  }
}
