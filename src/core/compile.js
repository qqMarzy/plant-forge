// ============================================================================
//  Plant Forge · компиляция: вид + зерно (seed) → конкретное растение
//
//  Здесь решается ВСЁ, что зависит от случая: сколько органов, где они сидят,
//  когда появятся (в днях), какие у них размеры. Геометрии тут нет — её строит
//  build.js под любой возраст. Одно и то же зерно всегда даёт то же растение,
//  а случайность каждого органа и каждого параметра независима: если подвинуть
//  один ползунок, остальные органы не «перетасуются».
// ============================================================================
import { TAU, Rng, mulberry32, hashStr, hash2, clamp, lerp, evalCurve, srgbToLinear, hexToRgb } from './math.js';
import { TYPES, findDef, rawParam, walkParts } from './schema.js';

export const MAX_ORGANS = 6000;

// параметры-размеры с логарифмической шкалой (так же решает и ползунок в редакторе)
export const isRelative = d => d.min > 0 && d.max / d.min >= 40;

// число + глубина в одном значении для шейдера: 7 зубчиков глубиной 0.3 → 7.3
const edgeCode = (n, d) => n > 0 ? n + clamp(d, 0.01, 0.99) : 0;

// читатель параметров одного органа: база × кривая(pos) ± разброс
function reader(part, seed, pos) {
  return function P(key) {
    const def = findDef(part.type, key);
    const raw = rawParam(part, key);
    if (!def) return raw;
    if (def.type === 'color' || def.type === 'enum' || def.type === 'bool' || def.type === 'curve') return raw;
    let v = raw, vr = 0, cv = null;
    if (raw && typeof raw === 'object') { v = raw.v; vr = raw.var || 0; cv = raw.curve || null; }
    if (typeof v !== 'number' || !isFinite(v)) v = def.def;
    if (cv && cv.length) v *= evalCurve(cv, pos);
    if (vr) {
      // размеры (длина, толщина, размер — шкала от 0.001 до метров) разбрасываются в долях самого значения:
      // «±15%» у листа в 3 см — это ±4.5 мм; остальное — в долях диапазона параметра
      const r = mulberry32(hash2(seed, hashStr(key)))() * 2 - 1;
      v = isRelative(def) ? v * (1 + r * vr) : v + r * vr * (def.max - def.min);
    }
    v = clamp(v, def.min, def.max);
    if (def.type === 'int') v = Math.round(v);
    if (def.type === 'angle') v *= Math.PI / 180;
    return v;
  };
}

export function compileSpecies(species, seed, opts = {}) {
  const linear = opts.linear !== false;
  const ctx = {
    conv: h => linear ? srgbToLinear(hexToRgb(h)) : hexToRgb(h),
    count: 0, overflow: false, partIndex: {},
  };
  let idx = 1;
  walkParts(species.root, p => { ctx.partIndex[p.id] = idx++; });
  const rootSeed = hash2(seed >>> 0, hashStr(species.root.id));
  const root = compileAxis(ctx, species.root, rootSeed, 0, null, true);
  return { species, seed, root, days: root.end, partIndex: ctx.partIndex, organs: ctx.count, overflow: ctx.overflow };
}

function compileOrgan(ctx, part, seed, pos, birth) {
  if (ctx.count >= MAX_ORGANS) { ctx.overflow = true; return null; }
  ctx.count++;
  switch (part.type) {
    case 'axis': return compileAxis(ctx, part, seed, pos, birth, false);
    case 'leaf': return compileLeaf(ctx, part, seed, pos, birth);
    case 'flower': return compileFlower(ctx, part, seed, pos, birth);
    case 'fruit': return compileFruit(ctx, part, seed, pos, birth);
    case 'spines': return compileSpines(ctx, part, seed, pos, birth);
  }
  return null;
}

// ---------- ось ----------
function compileAxis(ctx, part, seed, pos, birth, isRoot) {
  const P = reader(part, seed, pos);
  const rng = new Rng(hash2(seed, 0xA11));
  const n = Math.max(1, P('internodes'));
  const L = P('length');
  const spacing = P('spacing');
  const t0 = isRoot ? P('delay') : birth;
  const D = P('duration');
  const q = n > 1 ? clamp(2.2 / (n + 1), 0.22, 1) : 1;      // доля времени, за которую вытягивается одно междоузлие
  const ws = []; let wsum = 0;
  for (let i = 0; i < n; i++) { const w = Math.pow((i + 0.5) / n, spacing) * (1 + rng.signed() * 0.12); ws.push(w); wsum += w; }
  const segs = [], cum = [0];
  for (let i = 0; i < n; i++) {
    const a = rng.range(0, TAU);
    segs.push({
      len: L * ws[i] / wsum,
      birth: t0 + (n > 1 ? D * (1 - q) * i / (n - 1) : 0),
      dur: D * q,
      wobA: a,
      wobAng: rng.signed() * P('wobble'),
    });
    cum.push(cum[i] + segs[i].len);
  }
  const o = {
    kind: 'axis', part, pi: ctx.partIndex[part.id], seed, isRoot,
    birth: t0, n, segs, cum, finalLen: L,
    radius: P('thickness'), tip: P('tip'), profile: rawParam(part, 'profile'),
    ribs: P('ribs'), ribDepth: P('ribDepth'), ribPhase: rng.range(0, TAU),
    cap: P('cap'), flare: P('flare'), swell: P('swell'),
    curvature: P('curvature'), bendAz: rng.range(0, TAU), gravity: P('gravity'), nod: P('nod'),
    colBase: ctx.conv(P('colorBase')), col: ctx.conv(P('color')), colYoung: ctx.conv(P('colorYoung')),
    sway: P('sway'),
    pipe: P('pipe'), sag: P('sag'), coil: P('coil'), helix: P('helix'), bark: P('bark'), climb: P('climb'),
    kids: [], end: t0 + D, areoles: null,
  };
  o.rnd = rng.next();
  for (const child of part.children || []) placeChildren(ctx, o, child);
  for (const k of o.kids) o.end = Math.max(o.end, k.o.end);
  return o;
}

// ---------- расположение детей ----------
function placeChildren(ctx, parent, part) {
  if (!TYPES[part.type]) return;
  const PP = reader(part, hash2(parent.seed, hashStr(part.id)), 0.5);
  let attach = PP('attach');
  const prng = new Rng(hash2(parent.seed, hashStr(part.id) ^ 0x5bd1e995));
  const turn = PP('turn'), jit = PP('jitter'), skip = PP('skip'), stagger = PP('stagger');
  const rndAz = prng.range(0, TAU);
  const baseAz = PP('randomTurn') === false ? PP('phase') : rndAz;
  const spots = [];   // {seg, frac, az, pos, time, order}

  if (parent.kind === 'flower') {
    // у цветка дети растут из центра после раскрытия
    const cnt = PP('count');
    for (let k = 0; k < cnt; k++) {
      const j = prng.signed() * jit, sk = prng.next();
      if (sk < skip) continue;
      spots.push({ center: true, az: baseAz + k * TAU / cnt + j, pos: cnt > 1 ? k / (cnt - 1) : 0.5, time: parent.openStart + parent.openDur, order: k });
    }
  } else {
    const n = parent.n, segs = parent.segs, cum = parent.cum, total = Math.max(1e-6, parent.finalLen);
    const locate = s => {
      const x = clamp(s, 0, 1) * total;
      let i = 0;
      while (i < n - 1 && cum[i + 1] < x) i++;
      return [i, clamp((x - cum[i]) / Math.max(1e-6, segs[i].len), 0, 1)];
    };
    if (attach === 'center') attach = 'tip';
    if (attach === 'nodes') {
      const per = PP('perNode'), from = PP('from'), to = PP('to');
      let ni = 0;
      for (let j = 1; j < n; j++) {
        const s = cum[j] / total;
        if (s < from - 1e-6 || s > to + 1e-6) continue;
        for (let k = 0; k < per; k++) {
          const jv = prng.signed() * jit, sk = prng.next();
          if (sk < skip) continue;
          spots.push({ seg: j - 1, frac: 1, az: baseAz + ni * turn + k * TAU / per + jv, pos: s, time: segs[j - 1].birth, order: 0 });
        }
        ni++;
      }
    } else if (attach === 'along') {
      const cnt = PP('count'), from = PP('from'), to = PP('to');
      const ribs = PP('onRibs') && parent.ribs > 0 ? parent.ribs : 0;
      const rows = ribs || 1;
      for (let r = 0; r < rows; r++) {
        for (let k = 0; k < cnt; k++) {
          const jv = prng.signed() * jit, sk = prng.next();
          if (sk < skip) continue;
          const t = (k + 0.5 + (ribs ? (r % 2) * 0.5 - 0.25 : 0)) / cnt;
          const s = from + (to - from) * clamp(t, 0, 1);
          const [seg, frac] = locate(s);
          const az = ribs ? parent.ribPhase + r * TAU / ribs + jv * 0.15 : baseAz + k * turn + jv;
          spots.push({ seg, frac, az, pos: s, time: segs[seg].birth + frac * segs[seg].dur * 0.7, order: k });
        }
      }
    } else if (attach === 'tip') {
      const cnt = PP('count');
      for (let k = 0; k < cnt; k++) {
        const jv = prng.signed() * jit, sk = prng.next();
        if (sk < skip) continue;
        spots.push({ seg: n - 1, frac: 1, az: baseAz + k * TAU / cnt + jv, pos: cnt > 1 ? k / (cnt - 1) : 1, time: segs[n - 1].birth, order: k });
      }
    } else { // base
      const cnt = PP('count');
      for (let k = 0; k < cnt; k++) {
        const jv = prng.signed() * jit, sk = prng.next();
        if (sk < skip) continue;
        spots.push({ seg: 0, frac: 0, az: baseAz + k * turn + jv, pos: cnt > 1 ? k / (cnt - 1) : 0, time: segs[0].birth, order: k });
      }
    }
  }

  const ph = hashStr(part.id);
  spots.forEach((sp, i) => {
    const seed = hash2(parent.seed, hash2(ph, i + 1));
    const P = reader(part, seed, sp.pos);
    const birth = sp.time + P('delay') + sp.order * stagger;
    const organ = compileOrgan(ctx, part, seed, sp.pos, birth);
    if (!organ) return;
    parent.kids.push({ o: organ, seg: sp.seg, frac: sp.frac, center: !!sp.center, az: sp.az, angle: P('angle') });
    if (part.type === 'spines' && attach === 'along' && PP('onRibs') && parent.ribs > 0 && !parent.areoles) {
      parent.areoles = { from: PP('from'), to: PP('to'), count: PP('count'), organ };
    }
  });
}

// ---------- лист ----------
function compileLeaf(ctx, part, seed, pos, birth) {
  const P = reader(part, seed, pos);
  const rng = new Rng(hash2(seed, 0x1EAF));
  const irr = P('irregular');
  const dur = P('duration');
  return {
    kind: 'leaf', part, pi: ctx.partIndex[part.id], birth, dur, end: birth + dur,
    length: P('length') * (1 + rng.signed() * 0.12 * irr) * (rng.chance(0.12 * irr) ? 0.72 : 1),
    width: P('width') * (1 + rng.signed() * 0.12 * irr),
    shapeA: Math.log(0.5) / Math.log(P('widest')), shapeB: lerp(0.4, 1.6, P('pointy')),
    petiole: P('petiole'), petioleWidth: P('petioleWidth'), thickness: P('thickness'),
    fold: P('fold'), droop: P('droop') * (1 + rng.signed() * 0.25 * irr), curl: P('curl'), wave: P('wave'),
    twist: rng.signed() * 0.45 * irr, lateral: rng.signed() * 0.35 * irr, asym: rng.signed() * 0.14 * irr,
    angJ: rng.signed() * 0.18 * irr, phase: rng.range(0, TAU), sway: P('sway'),
    col: ctx.conv(P('color')), light: ctx.conv(P('colorLight')), young: ctx.conv(P('colorYoung')),
    tipCol: ctx.conv(P('tipColor')), tipAmount: P('tipAmount'), tint: rng.next() * 0.15,
    teethCode: edgeCode(P('teeth'), P('teethDepth')), lobeCode: edgeCode(P('lobes'), P('lobeDepth')),
    notch: P('notch'), heart: P('heart'), veins: P('veins'), rnd: rng.next(),
    cluster: P('cluster'), widest: P('widest'), pointy: P('pointy'), shade: P('shade'),
  };
}

// ---------- цветок ----------
function compileFlower(ctx, part, seed, pos, birth) {
  const P = reader(part, seed, pos);
  const rng = new Rng(hash2(seed, 0xF10E));
  const irr = P('irregular');
  const budDur = P('bud'), openDur = P('bloom'), openStart = birth + budDur;
  const np = P('petals'), layers = P('layers'), rot0 = rng.range(0, TAU);
  const petals = [], sepals = [];
  for (let layer = 0; layer < layers; layer++) {
    for (let i = 0; i < np; i++) {
      petals.push({
        az: rot0 + (i + layer * 0.5) / np * TAU + rng.signed() * 0.1 * irr,
        lenS: (1 + rng.signed() * 0.1 * irr) * Math.pow(0.76, layer),
        angJ: rng.signed() * 0.12 * irr, twist: rng.signed() * 0.25 * irr,
        lateral: rng.signed() * 0.18 * irr, asym: rng.signed() * 0.08 * irr,
        layer, open: openStart + (layer * 0.06 + rng.next() * 0.05 * irr) * openDur, phase: rng.range(0, TAU),
      });
    }
  }
  const ns = P('sepals');
  for (let i = 0; i < ns; i++) {
    sepals.push({ az: rot0 + (i + 0.5) / ns * TAU + rng.signed() * 0.12 * irr, lenS: 1 + rng.signed() * 0.15 * irr,
      angJ: rng.signed() * 0.15 * irr, twist: rng.signed() * 0.3 * irr });
  }
  const o = {
    kind: 'flower', part, pi: ctx.partIndex[part.id], seed, birth, budDur, openStart, openDur,
    size: P('size'), width: P('width'),
    shapeA: Math.log(0.5) / Math.log(P('widest')), shapeB: lerp(1.3, 0.4, P('round')),
    open: P('open'), cup: P('cup'), curl: P('curl'), ruffle: P('ruffle'),
    center: P('center'), centerHeight: P('centerHeight'), sepalSize: P('sepalSize'),
    petalBase: ctx.conv(P('petalBase')), petal: ctx.conv(P('petal')), petalTip: ctx.conv(P('petalTip')),
    centerCol: ctx.conv(P('centerColor')), sepalCol: ctx.conv(P('sepalColor')),
    sway: P('sway'), phase: rng.range(0, TAU), petals, sepals, kids: [],
    stalk: P('stalk'), notch: P('notch'), fringe: P('fringe'), veins: P('veins'), rnd: rng.next(), tube: P('tube'),
  };
  for (const child of part.children || []) placeChildren(ctx, o, child);
  const wither = P('wither');
  o.witherStart = wither > 0 ? openStart + openDur + wither : (o.kids.length ? openStart + openDur + 0.5 : Infinity);
  o.witherDur = Math.max(0.5, openDur * 0.7);
  o.end = openStart + openDur;
  if (isFinite(o.witherStart)) o.end = Math.max(o.end, o.witherStart + o.witherDur);
  for (const k of o.kids) o.end = Math.max(o.end, k.o.end);
  return o;
}

// ---------- плод ----------
function compileFruit(ctx, part, seed, pos, birth) {
  const P = reader(part, seed, pos);
  const rng = new Rng(hash2(seed, 0xF2017));
  const irr = P('irregular');
  const dur = P('duration'), ripenStart = birth + P('ripenDelay'), ripenDur = P('ripen');
  return {
    kind: 'fruit', part, pi: ctx.partIndex[part.id], birth, dur, ripenStart, ripenDur,
    end: Math.max(birth + dur, ripenStart + ripenDur),
    size: P('size') * (1 + rng.signed() * 0.1 * irr), elong: P('elong') * (1 + rng.signed() * 0.06 * irr),
    lobes: P('lobes'), lobeDepth: P('lobeDepth'), point: P('point'), dent: P('dent'),
    stalk: P('stalk'), hang: P('hang'), calyx: P('calyx'), calyxSize: P('calyxSize'),
    unripe: ctx.conv(P('unripe')), ripe: ctx.conv(P('ripe')), stalkCol: ctx.conv(P('stalkColor')),
    sway: P('sway'), lobePhase: rng.range(0, TAU), squash: 1 + rng.signed() * 0.08 * irr,
    tilt: rng.signed() * 0.25 * irr, calyxRot: rng.range(0, TAU),
    grains: P('grains'), awn: P('awn'), awnCol: ctx.conv(P('awnColor')), gloss: P('gloss'), rnd: rng.next(),
  };
}

// ---------- колючки ----------
function compileSpines(ctx, part, seed, pos, birth) {
  const P = reader(part, seed, pos);
  const rng = new Rng(hash2(seed, 0x5917E));
  const per = P('perCluster'), spread = P('spread');
  const spines = [];
  const central = per >= 3;
  for (let s = 0; s < per; s++) {
    if (central && s === 0) { spines.push({ theta: rng.next() * 0.15, phi: rng.range(0, TAU), lenS: 1.25 }); continue; }
    const k = central ? s - 1 : s, cnt = central ? per - 1 : per;
    spines.push({ theta: spread * (0.75 + rng.next() * 0.35), phi: k / cnt * TAU + rng.signed() * 0.3, lenS: 0.7 + rng.next() * 0.4 });
  }
  const dur = P('duration');
  return {
    kind: 'spines', part, pi: ctx.partIndex[part.id], birth, dur, end: birth + dur,
    length: P('length'), thick: P('thickness'), areole: P('areole'), spines,
    col: ctx.conv(P('color')), tipCol: ctx.conv(P('tipColor')), areoleCol: ctx.conv(P('areoleColor')),
    rnd: rng.next(),
  };
}
