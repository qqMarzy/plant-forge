// ============================================================================
//  Plant Forge · математика: случайность, вектора, цвета, кривые
//  Всё здесь без зависимостей и без хитростей JS — переносится в C# один в один.
// ============================================================================

export const TAU = Math.PI * 2;
export const UP = [0, 1, 0];
export const DOWN = [0, -1, 0];
export const DEG = Math.PI / 180;

// ---------- случайные числа ----------
// mulberry32 — быстрый детерминированный генератор: один и тот же seed → те же числа
export function mulberry32(a) {
  return function () {
    a |= 0; a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

// FNV-1a: строка → 32-битное число (для id частей и имён параметров)
export function hashStr(s) {
  let h = 2166136261 >>> 0;
  for (let i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 16777619); }
  return h >>> 0;
}

// смешивание двух чисел в новое зерно (murmur-подобный финализатор)
export function hash2(a, b) {
  let h = (a ^ 0x9e3779b9) >>> 0;
  h = Math.imul(h ^ (b >>> 0), 0x85ebca6b);
  h ^= h >>> 13; h = Math.imul(h, 0xc2b2ae35); h ^= h >>> 16;
  return h >>> 0;
}

export class Rng {
  constructor(seed) { this.n = mulberry32(seed >>> 0); }
  next() { return this.n(); }
  range(a, b) { return a + (b - a) * this.n(); }
  int(a, b) { return a + Math.floor(this.n() * (b - a + 1)); }
  signed() { return this.n() * 2 - 1; }
  chance(p) { return this.n() < p; }
}

// ---------- вектора (массивы из трёх чисел) ----------
export const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
export const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
export const mul = (a, s) => [a[0] * s, a[1] * s, a[2] * s];
export const madd = (a, b, s) => [a[0] + b[0] * s, a[1] + b[1] * s, a[2] + b[2] * s];
export const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
export const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
export const vlen = a => Math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
export function norm(a, fb) {
  const l = vlen(a);
  return l > 1e-9 ? [a[0] / l, a[1] / l, a[2] / l] : (fb || UP);
}
// любой единичный вектор, перпендикулярный v
export function perp(v) { return norm(cross(Math.abs(v[1]) < 0.9 ? UP : [1, 0, 0], v)); }
// поворот v вокруг единичной оси k на угол ang (формула Родрига)
export function rot(v, k, ang) {
  const c = Math.cos(ang), s = Math.sin(ang), kv = cross(k, v), kd = dot(k, v) * (1 - c);
  return [v[0] * c + kv[0] * s + k[0] * kd, v[1] * c + kv[1] * s + k[1] * kd, v[2] * c + kv[2] * s + k[2] * kd];
}
// повернуть направление d к цели target на долю t угла между ними
export function turnToward(d, target, t) {
  const c = Math.max(-1, Math.min(1, dot(d, target)));
  const ang = Math.acos(c);
  if (ang < 1e-5) return d;
  const axis = norm(cross(d, target), perp(d));
  return rot(d, axis, ang * t);
}
// направление по азимуту в плоскости рамки (n, b)
export const azDir = (n, b, az) => norm(add(mul(n, Math.cos(az)), mul(b, Math.sin(az))));

// кубический Эрмит: точка и касательная на отрезке a→b
export function hermite(a, ta, b, tb, t) {
  const t2 = t * t, t3 = t2 * t;
  const h00 = 2 * t3 - 3 * t2 + 1, h10 = t3 - 2 * t2 + t, h01 = -2 * t3 + 3 * t2, h11 = t3 - t2;
  const g00 = 6 * t2 - 6 * t, g10 = 3 * t2 - 4 * t + 1, g01 = -6 * t2 + 6 * t, g11 = 3 * t2 - 2 * t;
  return [
    [a[0] * h00 + ta[0] * h10 + b[0] * h01 + tb[0] * h11,
      a[1] * h00 + ta[1] * h10 + b[1] * h01 + tb[1] * h11,
      a[2] * h00 + ta[2] * h10 + b[2] * h01 + tb[2] * h11],
    [a[0] * g00 + ta[0] * g10 + b[0] * g01 + tb[0] * g11,
      a[1] * g00 + ta[1] * g10 + b[1] * g01 + tb[1] * g11,
      a[2] * g00 + ta[2] * g10 + b[2] * g01 + tb[2] * g11]];
}

// ---------- цвет ----------
export function hexToRgb(h) {
  const n = parseInt(String(h).replace('#', ''), 16) || 0;
  return [(n >> 16 & 255) / 255, (n >> 8 & 255) / 255, (n & 255) / 255];
}
export function rgbToHex(c) {
  const t = x => Math.max(0, Math.min(255, Math.round(x * 255))).toString(16).padStart(2, '0');
  return '#' + t(c[0]) + t(c[1]) + t(c[2]);
}
export const srgbToLinear = c => c.map(x => x <= 0.04045 ? x / 12.92 : Math.pow((x + 0.055) / 1.055, 2.4));
export const mixC = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
export const scaleC = (a, s) => [a[0] * s, a[1] * s, a[2] * s];

// ---------- плавность ----------
export const clamp = (x, a, b) => x < a ? a : x > b ? b : x;
export const clamp01 = x => x < 0 ? 0 : x > 1 ? 1 : x;
export const smooth = x => { x = clamp01(x); return x * x * (3 - 2 * x); };
export const lerp = (a, b, t) => a + (b - a) * t;
// доля роста органа: 0 до рождения, плавно до 1 за время dur
export const grow = (age, birth, dur) => dur <= 0 ? (age >= birth ? 1 : 0) : smooth((age - birth) / dur);

// ---------- кривые ----------
// кривая — массив точек [x, y], x по возрастанию в 0..1; между точками — плавный переход
export function evalCurve(pts, x) {
  if (!pts || !pts.length) return 1;
  x = clamp01(x);
  if (x <= pts[0][0]) return pts[0][1];
  for (let i = 0; i < pts.length - 1; i++) {
    const a = pts[i], b = pts[i + 1];
    if (x <= b[0]) {
      const t = (x - a[0]) / Math.max(1e-6, b[0] - a[0]);
      // Катмулл–Ром по y с соседями: плавно, без «ступенек» в точках
      const p0 = pts[Math.max(0, i - 1)][1], p3 = pts[Math.min(pts.length - 1, i + 2)][1];
      const t2 = t * t, t3 = t2 * t;
      return 0.5 * ((2 * a[1]) + (-p0 + b[1]) * t + (2 * p0 - 5 * a[1] + 4 * b[1] - p3) * t2 + (-p0 + 3 * a[1] - 3 * b[1] + p3) * t3);
    }
  }
  return pts[pts.length - 1][1];
}

// плавная ступенька между a и b
export const smoothstep = (a, b, x) => { const t = clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); };
export const frac = x => x - Math.floor(x);
export const angleBetween = (a, b) => Math.acos(Math.max(-1, Math.min(1, dot(a, b))));
// повернуть направление d к цели на угол ang (но не дальше самой цели)
export function turnBy(d, target, ang) {
  const full = angleBetween(d, target);
  if (full < 1e-5 || ang <= 0) return d;
  const axis = norm(cross(d, target), perp(d));
  return rot(d, axis, Math.min(ang, full));
}
