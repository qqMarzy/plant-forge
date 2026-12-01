// ============================================================================
//  Plant Forge · окно просмотра (WebGL2, без внешних библиотек) — v2
//
//  Один процедурный материал на всё растение. Вид поверхности — в uv.z:
//    0 SOLID    — стебли, плоды, цветоложе; кора, рёбра вдали и ареолы — шейдером
//    1 BLADE    — лист/лепесток: точный контур, зубчики, лопасти, выемка, жилки, рябь
//    2 SPRITE   — карточка к камере: ягода, колосок, облако листвы, игла, бутон
//    3 RIBBON   — тонкий стебель лентой к камере
//    4 CARD     — неподвижная карточка с рисунком: пучок колючек, дальний цветок
//    5 IMPOSTOR — плод-эллипсоид: пересечение луча, своя глубина (отдельный проход)
//  Ветер — в вершинном шейдере по атрибуту гибкости. Края вырезов сглажены
//  через alpha-to-coverage. Тени учитывают вырезы. Фон рисуется тут же.
// ============================================================================

const M4 = {
  mul(a, b) {
    const o = new Float32Array(16);
    for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) {
      let s = 0;
      for (let k = 0; k < 4; k++) s += a[k * 4 + i] * b[j * 4 + k];
      o[j * 4 + i] = s;
    }
    return o;
  },
  persp(fovy, aspect, near, far) {
    const f = 1 / Math.tan(fovy / 2), nf = 1 / (near - far);
    return new Float32Array([f / aspect, 0, 0, 0, 0, f, 0, 0, 0, 0, (far + near) * nf, -1, 0, 0, 2 * far * near * nf, 0]);
  },
  ortho(l, r, b, t, n, f) {
    return new Float32Array([2 / (r - l), 0, 0, 0, 0, 2 / (t - b), 0, 0, 0, 0, -2 / (f - n), 0,
      -(r + l) / (r - l), -(t + b) / (t - b), -(f + n) / (f - n), 1]);
  },
  look(e, c, up = [0, 1, 0]) {
    const z = nrm([e[0] - c[0], e[1] - c[1], e[2] - c[2]]);
    let x = crs(up, z);
    if (Math.hypot(...x) < 1e-6) x = crs([1, 0, 0], z);
    x = nrm(x);
    const y = crs(z, x);
    return new Float32Array([x[0], y[0], z[0], 0, x[1], y[1], z[1], 0, x[2], y[2], z[2], 0,
      -(x[0] * e[0] + x[1] * e[1] + x[2] * e[2]), -(y[0] * e[0] + y[1] * e[1] + y[2] * e[2]), -(z[0] * e[0] + z[1] * e[1] + z[2] * e[2]), 1]);
  },
};
const nrm = a => { const l = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };
const crs = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const lin = h => { const n = parseInt(h.slice(1), 16); return [(n >> 16) & 255, (n >> 8) & 255, n & 255].map(v => { v /= 255; return v <= 0.04045 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); };

// ---------- общие куски шейдеров ----------
const COMMON = `
const float PI = 3.14159265;
float h11(float x) { return fract(sin(x * 127.1 + 311.7) * 43758.5453); }
float aa(float d, float w) { return clamp(d / max(w, 1e-6) + 0.5, 0.0, 1.0); }
// контур пластины: та же формула, что bladeOutline в src/core/mesh.js
float bladeOutline(float u, vec4 sh, vec4 sh2) {
  if (u < 0.0 || u > 1.0) return 0.0;
  float s = pow(max(0.0, sin(PI * pow(max(u, 1e-4), sh.x))), sh.y);
  float heart = sh2.z;
  if (heart > 0.0) s = max(s, heart * sqrt(max(0.0, sin(PI * min(1.0, (u + 0.03) / 0.55)))) * (1.0 - smoothstep(0.2, 0.6, u)));
  float tN = floor(sh.z), tD = sh.z - tN;
  if (tN > 0.5 && tD > 0.0) s *= 1.0 - tD * 0.6 * pow(1.0 - fract(u * tN), 1.5) * smoothstep(0.0, 0.12, u) * (1.0 - smoothstep(0.9, 1.0, u));
  float lN = floor(sh.w), lD = sh.w - lN;
  if (lN > 0.5 && lD > 0.0) s *= 1.0 - lD * (0.5 + 0.5 * cos(2.0 * PI * u * lN)) * (1.0 - smoothstep(0.82, 1.0, u));
  return s;
}
float bladeAlpha(vec2 uv, vec4 sh, vec4 sh2) {
  float u = uv.x, v = uv.y, av = abs(v);
  vec2 fw = fwidth(uv);
  float s = bladeOutline(u, sh, sh2);
  float a = aa(s - av, fw.y + abs(dFdx(s)) + abs(dFdy(s)));
  if (sh2.x > 0.0) a *= aa((1.0 - sh2.x * 0.35 * (1.0 - av / max(s, 1e-3))) - u, fw.x);            // выемка на кончике
  if (sh2.z > 0.0) a *= max(aa(av - sh2.z * 0.22 * (1.0 - u / 0.14), fw.y), aa(u - 0.14, fw.x)); // вырез у черешка
  return a;
}
// веточка-карточка: n листочков поочерёдно по сторонам стебелька + верхний листочек.
// uv: u вдоль (0..1), v поперёк (-1..1). sh = [n + где шире, длина/полуширина, зубчики, ширина листочка]
float sprayAlpha(vec2 uv, vec4 sh, vec4 sh2, float rnd, vec2 fw, out float tone, out float mid) {
  float n = floor(sh.x), asp = max(sh.y, 0.3);
  vec4 lf = vec4(log(0.5) / log(clamp(fract(sh.x), 0.15, 0.85)), sh2.x, sh.z, 0.0);
  vec2 P = vec2(uv.x * asp, uv.y);
  float px = max(fw.x * asp, fw.y);
  float th = 0.85, L = 0.95 / sin(th), W = L * sh.w, side = n - 1.0, tl = min(1.3, asp * 0.4);
  float a = aa(0.035 - abs(P.y), px) * step(P.x, asp - tl * 0.6);
  tone = 0.75; mid = a;
  for (int k = 0; k < 15; k++) {
    float fk = float(k);
    if (fk >= side) break;
    float t = (fk + 0.5) / side, sg = mod(fk, 2.0) < 0.5 ? 1.0 : -1.0;
    float sc = 0.7 + 0.3 * sin(PI * (0.15 + 0.85 * t));
    vec2 d = vec2(cos(th), sg * sin(th));
    vec2 q = P - vec2(mix(0.04 * asp, max(0.04 * asp, asp - L * cos(th) * sc - tl * 0.35), t), 0.0);
    float al = dot(q, d), bl = q.x * d.y - q.y * d.x, Lk = L * sc;
    if (al > 0.0 && al < Lk) {
      float w = W * sc * bladeOutline(al / Lk, lf, vec4(0.0));
      float ai = aa(w - abs(bl), px);
      if (ai > a) { a = ai; tone = 0.86 + 0.26 * h11(fk * 3.7 + rnd * 17.0); mid = 1.0 - smoothstep(0.0, 0.14, abs(bl) / max(w, 1e-3)); }
    }
  }
  vec2 q = P - vec2(asp - tl, 0.0);
  if (q.x > 0.0 && q.x < tl) {
    float w = W * (tl / L) * bladeOutline(q.x / tl, lf, vec4(0.0));
    float ai = aa(w - abs(q.y), px);
    if (ai > a) { a = ai; tone = 0.92 + 0.16 * h11(rnd * 23.0); mid = 1.0 - smoothstep(0.0, 0.14, abs(q.y) / max(w, 1e-3)); }
  }
  return a;
}
// профиль рёбер — та же формула, что ribShape в mesh.js: (s, ds/dθ)
vec2 ribS(float th, float ribs, float depth, float phase) {
  float a = ribs * (th - phase);
  float f = max(1e-3, 0.5 + 0.5 * cos(a));
  return vec2(1.0 - depth * (1.0 - pow(f, 0.7)), depth * 0.7 * pow(f, -0.3) * (-0.5 * ribs * sin(a)));
}
// направления роста u и v по поверхности (по производным — касательные не нужны)
void uvFrame(vec3 p, vec2 uv, vec3 N, out vec3 Tu, out vec3 Tv) {
  vec3 dp1 = dFdx(p), dp2 = dFdy(p);
  vec2 d1 = dFdx(uv), d2 = dFdy(uv);
  vec3 a = cross(dp2, N), b = cross(N, dp1);
  float sg = dot(dp1, a) < 0.0 ? -1.0 : 1.0;
  Tu = (a * d1.x + b * d2.x) * sg; Tv = (a * d1.y + b * d2.y) * sg;
  Tu *= inversesqrt(max(dot(Tu, Tu), 1e-24)); Tv *= inversesqrt(max(dot(Tv, Tv), 1e-24));
}
// рисунки карточек. p — точка на карточке (-1..1), pw — размер пикселя в этих единицах.
// nl — нормаль в базисе карточки, mixC — доля второго цвета (-1 — опушка), tone — яркость
float spriteAlpha(float type, vec2 p, vec2 pw, vec4 sh, vec4 sh2, float rnd, out vec3 nl, out float mixC, out float tone) {
  nl = vec3(0.0, 0.0, 1.0); mixC = 0.0; tone = 1.0;
  float t = mod(type, 16.0);
  float pm = max(pw.x, pw.y);
  if (t < 0.5) {                                   // ягода / бутон
    float r = length(p);
    nl = vec3(p, sqrt(max(0.0, 1.0 - r * r)));
    return aa(1.0 - r, pm);
  }
  if (t < 1.5) {                                   // колосок: зёрна веером + ости
    float n = max(1.0, floor(sh.w)), awnF = fract(sh.w);
    float gTop = 1.0 - 2.0 * awnF, gh = (gTop + 1.0) * 0.5, hn = (n - 1.0) * 0.5;
    float ax = 0.36 + 0.12 / n, ay = gh * 0.95;
    float best = 9.0, a = 0.0, awn = 0.0;
    for (int i = 0; i < 6; i++) {
      if (float(i) >= n) break;
      float side = hn > 0.0 ? (float(i) - hn) / hn : 0.0;
      vec2 c = vec2(side * 0.48, -1.0 + gh * (1.0 - 0.18 * abs(side)));
      float ang = -side * 0.42, ca = cos(ang), sa = sin(ang);
      vec2 q = p - c; q = vec2(ca * q.x + sa * q.y, -sa * q.x + ca * q.y);
      vec2 e = q / vec2(ax, ay);
      float d = 1.0 - dot(e, e);
      float ai = aa(d * 0.5 * min(ax, ay), pm);
      if (ai > 0.0 && abs(side) < best) { best = abs(side); nl = normalize(vec3(e.x, e.y * 0.5, sqrt(max(d, 0.0)) + 0.2)); tone = 0.92 + 0.16 * h11(float(i) + rnd * 31.0); }
      a = max(a, ai);
      if (awnF > 0.0) {                            // ость от кончика зерна вверх
        vec2 tip = c + vec2(-sa, ca) * ay;
        vec2 dir = normalize(vec2(side * 0.16, 1.0));
        vec2 w = p - tip; float along = dot(w, dir), len = 1.0 - tip.y;
        float dist = abs(w.x * dir.y - w.y * dir.x);
        if (along > 0.0 && along < len) awn = max(awn, aa(0.035 * (1.0 - along / len) + 0.012 - dist, pw.x));
      }
    }
    if (a < 0.5 && awn > a) { mixC = 1.0; nl = vec3(0.0, 0.25, 1.0); tone = 1.0; return awn; }
    return a;
  }
  if (t < 2.5) {                                   // пучок колючек (звёздочка) + опушка
    float n = floor(sh.w), r = length(p), ar = sh2.w, a = 0.0;
    if (r < ar) { mixC = -1.0; nl = normalize(vec3(p / ar * 0.7, 1.0)); return aa(ar - r, pm); }
    for (int i = 0; i < 16; i++) {
      if (float(i) >= n) break;
      float fi = float(i);
      float ang = (fi + 0.5 * h11(fi + rnd * 17.0)) / n * 2.0 * PI;
      vec2 dir = vec2(cos(ang), sin(ang));
      float len = 0.62 + 0.38 * h11(fi * 3.1 + rnd * 29.0);
      float along = dot(p, dir), dist = abs(p.x * dir.y - p.y * dir.x);
      if (along > 0.0 && along < len) {
        float ai = aa(0.05 * (1.0 - along / len) + 0.01 - dist, pm);
        if (ai > a) { a = ai; mixC = along / len; nl = normalize(vec3(dir * 0.25, 1.0)); }
      }
    }
    return a;
  }
  if (t < 3.5) {                                   // игла вдоль карточки
    float y = p.y * 0.5 + 0.5, w = 0.9 * (1.0 - y) + 0.1;
    mixC = y * y;
    nl = vec3(p.x / w, 0.0, sqrt(max(0.0, 1.0 - p.x * p.x / (w * w))));
    return aa(w - abs(p.x), pw.x) * aa(1.0 - y, pw.y);
  }
  if (t < 4.5) {                                   // облако листвы: листья в круге
    float n = max(3.0, floor(sh.w)), ls = fract(sh.w) * 2.0 + 0.2;
    float a = 0.0;
    for (int i = 0; i < 12; i++) {
      if (float(i) >= n) break;
      float fi = float(i);
      float sz = min(ls * (0.42 + 0.18 * h11(fi * 2.9 + rnd)), 0.45);
      float ra = sqrt(h11(fi * 1.7 + rnd * 13.0)) * (0.97 - sz), an = h11(fi * 5.3 + rnd * 7.0) * 2.0 * PI;
      vec2 c = vec2(cos(an), sin(an)) * ra;
      float ang = h11(fi * 9.1 + rnd * 3.0) * 2.0 * PI;
      vec2 q = p - c; q = vec2(cos(ang) * q.x + sin(ang) * q.y, -sin(ang) * q.x + cos(ang) * q.y) / sz;
      float u = q.y * 0.5 + 0.5;
      if (u > 0.0 && u < 1.0) {
        float w = pow(max(0.0, sin(PI * pow(u, 0.8))), 0.9) * 0.42;
        float ai = aa((w - abs(q.x)) * sz, pm);
        if (ai > 0.02) {
          a = max(a, ai);
          tone = (0.84 + 0.26 * h11(fi * 4.7 + rnd * 11.0)) * (1.0 - 0.2 * (1.0 - smoothstep(-0.6, 0.15, c.y)));
          if (abs(q.x) < 0.03 && u > 0.08) tone *= 1.1;                      // жилка
          mixC = 0.45 * h11(fi * 6.1 + rnd * 5.0);
          nl = normalize(vec3(c * 1.2 + vec2(q.x * 0.3, 0.0), 1.0));
        }
      }
    }
    return a;
  }
  // дальний цветок: звезда лепестков + серединка
  float n = max(3.0, floor(sh.w)), wd = fract(sh.w) * 1.5;
  float r = length(p), th = atan(p.y, p.x), cr = sh2.w > 0.0 ? sh2.w : 0.24;
  if (r < cr) { mixC = 1.0; nl = normalize(vec3(p / cr * 0.6, 1.0)); return 1.0; }
  float sect = abs(fract(th / (2.0 * PI) * n + rnd) - 0.5) * 2.0;
  float pwS = wd * sin(PI * min(1.0, pow(r, 0.85))) * 1.2;
  nl = normalize(vec3(p * 0.35, 1.0));
  tone = 0.9 + 0.1 * r;
  return aa(pwS - sect, pm * n / (PI * max(r, 0.05))) * aa(1.0 - r, pm);
}`;

const WIND = `
uniform float uTime, uWind;
vec3 windOffset(vec3 p, vec3 n, vec3 f) {
  float ph = p.x * 0.8 + p.z * 0.6;
  float b = f.x * f.x * uWind;
  float s = sin(uTime * 0.9 + ph) * 0.65 + sin(uTime * 1.73 + ph * 1.7) * 0.35;
  vec3 off = vec3(0.92, 0.0, 0.38) * b * s * 0.035;
  off.y -= abs(b * s) * 0.006;
  off += n * f.y * uWind * 0.012 * sin(uTime * 3.3 + ph * 5.0 + p.y * 7.0);
  return p + off;
}`;
const SRGB = `
vec3 toSRGB(vec3 c) { c = clamp(c, 0.0, 1.0); return mix(c * 12.92, 1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }`;
const SHADOW = `
uniform highp sampler2DShadow uShadow;
float shadowAt(vec4 lp) {
  vec3 p = lp.xyz / lp.w * 0.5 + 0.5;
  if (p.x < 0.0 || p.x > 1.0 || p.y < 0.0 || p.y > 1.0 || p.z > 1.0) return 1.0;
  vec2 ts = 1.0 / vec2(textureSize(uShadow, 0));
  float s = 0.0;
  for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
    s += texture(uShadow, vec3(p.xy + vec2(float(x), float(y)) * ts * 1.3, p.z - 0.0012));
  return s / 9.0;
}`;
// освещение: небо/земля, солнце с тенью, просвет, блик
const LIGHT = `
uniform vec3 uL, uSky, uGround, uSun, uEye;
uniform float uSel, uSelAmt, uTime2, uDbg;
vec3 shade(vec3 col, vec3 N, vec3 W, float sh, float trans, float gloss, float part) {
  float ndl = max(dot(N, uL), 0.0), tr = max(-dot(N, uL), 0.0);
  vec3 hemi = mix(uGround, uSky, 0.5 * N.y + 0.5) * 1.5;
  vec3 c = col * (hemi / PI + uSun * (2.6 / PI * ndl + trans * tr) * mix(0.25, 1.0, sh));
  if (gloss > 0.0) {
    vec3 H = normalize(uL + normalize(uEye - W));
    c += uSun * pow(max(dot(N, H), 0.0), 40.0 + 60.0 * gloss) * gloss * 0.55 * sh;
  }
  if (uSelAmt > 0.0 && abs(part - uSel) < 0.5) {
    float p = 0.55 + 0.45 * sin(uTime2 * 6.0);
    c = mix(c, c * 1.35 + vec3(0.09, 0.06, 0.02), uSelAmt * p);
  }
  return c;
}`;

const ATTRS_IN = `
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNor; layout(location=2) in vec3 aCol; layout(location=3) in vec3 aFlex;
layout(location=4) in vec4 aUV; layout(location=5) in vec4 aSh; layout(location=6) in vec4 aSh2;
uniform mat4 uVP, uLVP; uniform vec3 uEye, uFace; uniform float uOrtho;`;

// вершинный шейдер растения: общий для кадра и теней (в тенях карточки смотрят на солнце)
const PLANT_VS = `#version 300 es
${ATTRS_IN}
out vec3 vN; out vec3 vC; out vec4 vL; out vec2 vT; flat out vec2 vK; flat out vec4 vSh; flat out vec4 vSh2; out vec3 vW; out vec3 vR; out vec3 vU; out vec3 vV; flat out float vPart;
${WIND}
void main() {
  vec3 P = windOffset(aPos, aNor, aFlex), C = P;
  vec3 N = aNor;
  float kind = aUV.z;
  vec3 V = uOrtho > 0.5 ? uFace : normalize(uEye - P);
  vec3 R = vec3(1.0, 0.0, 0.0), U = vec3(0.0, 1.0, 0.0);
  bool facing = false;
  if (kind > 1.5 && kind < 2.5) {                       // карточка к камере
    facing = true;
    float hH = aSh.z;
    if (aSh.y >= 32.0) {                               // диск: к камере, но сплющен, как наклонённый круг
      vec3 A = normalize(aNor);
      float c = dot(A, V);
      vec3 Up = A - c * V;
      float l = length(Up);
      U = l < 1e-4 ? vec3(0.0, 1.0, 0.0) : Up / l;
      R = normalize(cross(U, V));
      hH = aSh.z * max(abs(c), 0.32);
    } else if (aSh.y >= 16.0) {                        // осевая: крутится только вокруг своей оси
      vec3 A = normalize(aNor);
      R = cross(A, V);
      float l = length(R);
      R = l < 1e-4 ? (abs(V.y) < 0.99 ? normalize(cross(vec3(0.0, 1.0, 0.0), V)) : vec3(1.0, 0.0, 0.0)) : R / l;
      U = cross(V, R);
      hH = aSh.z * max(l, min(1.0, aSh.x / max(aSh.z, 1e-6)));   // вид вдоль оси — карточка укорачивается
    } else {
      R = cross(vec3(0.0, 1.0, 0.0), V);
      R = length(R) < 1e-3 ? vec3(1.0, 0.0, 0.0) : normalize(R);
      U = cross(V, R);
    }
    P += R * aUV.x * aSh.x + U * aUV.y * hH;
    N = V;
  } else if (kind > 2.5 && kind < 3.5) {                // лента к камере
    facing = true;
    vec3 T = normalize(aNor); R = cross(T, V);
    R = length(R) < 1e-4 ? normalize(cross(T, vec3(0.0, 1.0, 0.0)) + vec3(1e-4)) : normalize(R);
    P += R * aUV.y * aSh.x; U = T; N = V;
  }
  vN = N; vC = aCol; vT = aUV.xy; vK = aUV.zw; vSh = aSh; vSh2 = aSh2; vW = P; vR = R; vU = U; vV = V; vPart = aFlex.z;
  vL = uLVP * vec4(P, 1.0);
  // карточки сами себя не затеняют: глубину для тени берём по их центру
  if (facing) vL.z = (uLVP * vec4(C, 1.0)).z - 0.002;
  gl_Position = (uOrtho > 0.5 ? uLVP : uVP) * vec4(P, 1.0);
}`;

// всё, что постоянно для органа (вид поверхности, случайное число, параметры формы), — flat:
// иначе мельчайшие ошибки интерполяции раздувает хеш, и рисунок рассыпается в шум
const PLANT_IN = `in vec3 vN; in vec3 vC; in vec4 vL; in vec2 vT; flat in vec2 vK; flat in vec4 vSh; flat in vec4 vSh2; in vec3 vW; in vec3 vR; in vec3 vU; in vec3 vV; flat in float vPart;`;

const PLANT_FS = `#version 300 es
precision highp float;
${PLANT_IN}
out vec4 o;
${COMMON}
${SHADOW}
${SRGB}
${LIGHT}
void main() {
  float kind = vK.x, rnd = vK.y;
  vec3 N = normalize(vN), col = vC;
  float alpha = 1.0, trans = 0.29, gloss = 0.0;
  if (kind > 0.5 && kind < 1.5) {                       // пластина
    float style = floor(vSh2.y * 0.5) * 2.0, wr = vSh2.y - style;   // 0 лист, 2 лепесток, 4 мясистый лист, 6 веточка-карточка
    float sTone = 1.0, sMid = 0.0;
    alpha = style > 5.0 ? sprayAlpha(vT, vSh, vSh2, vK.y, fwidth(vT), sTone, sMid) : bladeAlpha(vT, vSh, vSh2);
    if (alpha < 0.02) discard;
    float petal = style > 1.0 && style < 3.0 ? 1.0 : 0.0;
    float u = vT.x, s = style > 5.0 ? 1.0 : bladeOutline(u, vSh, vSh2), av = abs(vT.y) / max(s, 0.05);
    float vein = 0.0;
    float veinS = fract(vSh2.w), roundS = floor(vSh2.w) * 0.1;      // сила жилок; скругление (объём)
    if (style > 5.0) { col *= sTone; vein = sMid * 0.7; av = 0.3; veinS = max(veinS, 0.5); }
    else if (veinS > 0.0) {
      if (petal < 0.5) {                                // лист: центральная и боковые жилки
        float mid = 1.0 - smoothstep(0.015, 0.07, av);
        float ph = u * 7.0 - av * 1.8 + rnd * 3.0;
        float dl = abs(fract(ph + 0.5) - 0.5);
        float lat = (1.0 - smoothstep(0.02, 0.05 + fwidth(ph), dl)) * smoothstep(0.08, 0.25, u) * (1.0 - smoothstep(0.5, 0.92, av));
        vein = max(mid * smoothstep(0.0, 0.04, u) * (1.0 - smoothstep(0.85, 1.0, u)), lat * 0.6);
      } else {                                          // лепесток: тонкие прожилки от основания
        float dl = abs(fract(av * 6.0 + 0.5) - 0.5);
        vein = (1.0 - smoothstep(0.06, 0.16 + fwidth(av) * 6.0, dl)) * (1.0 - smoothstep(0.1, 0.65, u)) * 0.55;
      }
    }
    col = mix(col, col * 1.24 + vec3(0.025, 0.03, 0.0), vein * veinS);
    col *= 1.0 - 0.12 * smoothstep(0.6, 1.0, av);
    if (style > 3.0) {                                  // мясистый: край скруглён наклоном нормали наружу
      if (!gl_FrontFacing) N = -N;
      vec3 Tu, Tv; uvFrame(vW, vT, N, Tu, Tv);
      float x = clamp(vT.y / max(s, 1e-3), -0.97, 0.97);
      N = normalize(N + Tv * x * inversesqrt(1.0 - x * x) * 0.7);
      col *= 1.0 - 0.1 * x * x;
    } else if (!gl_FrontFacing) { N = -N; col = col * 1.15 + vec3(0.015); }
    if (roundS > 0.0 && style < 3.0) {                  // объём светом: пластина «скатывается» от жилки к краям
      vec3 Tu, Tv; uvFrame(vW, vT, N, Tu, Tv);
      float x = clamp(vT.y / max(s, 0.05), -1.0, 1.0);
      N = normalize(N + Tv * x * (0.35 + 0.65 * x * x) * roundS * 1.1);
      col *= 1.0 - 0.08 * roundS * x * x;
    }
    if (wr > 0.0) {                                     // мелкая рябь — только нормалью
      vec3 Tu, Tv; uvFrame(vW, vT, N, Tu, Tv);
      float ph = u * 21.0 + vT.y * 6.0 + rnd * 6.2832;
      float k = wr * (0.3 + 0.7 * av) * 0.55;
      N = normalize(N + (Tu * cos(ph) + Tv * sin(ph * 0.73 + vT.y * 3.0)) * k);
      col *= 1.0 - 0.07 * wr * sin(ph);
    }
    trans = 0.42;
  } else if (kind > 1.5 && kind < 2.5 || kind > 3.5) {   // карточки
    vec3 nl; float mixC2, tone;
    alpha = spriteAlpha(vSh.y, vT, fwidth(vT), vSh, vSh2, rnd, nl, mixC2, tone);
    if (alpha < 0.02) discard;
    if (kind > 3.5) {
      vec3 T = normalize(cross(N, abs(N.y) < 0.95 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
      N = normalize(N * nl.z + T * nl.x * 0.35 + cross(N, T) * nl.y * 0.35);
      if (!gl_FrontFacing) N = -N;
    } else N = normalize(vR * nl.x + vU * nl.y + vV * nl.z);
    if (mixC2 < -0.5) col = mix(col, vec3(1.0, 0.97, 0.92), 0.5);
    else col = mix(col, vSh2.xyz, clamp(mixC2, 0.0, 1.0)) * tone;
    gloss = mod(vSh.y, 16.0) < 0.5 ? vSh2.w : 0.0;
    trans = 0.35;
  } else if (kind > 2.5 && kind < 3.5) {                // лента
    float v = clamp(vT.y, -1.0, 1.0);
    N = normalize(vR * v + vV * sqrt(max(0.0, 1.0 - v * v)));
  } else {                                              // обычная поверхность
    if (!gl_FrontFacing) N = -N;
    float u = vT.x, v = vT.y;
    if (vSh.x < -1.5) {                                 // трубка цветка: чешуйки черепицей, острия вверх
      float ru = u * 7.0, ri = floor(ru);
      float a = v * 9.0 + 0.5 * mod(ri, 2.0);
      vec2 q = vec2(fract(a) - 0.5, fract(ru));
      float w = 0.52 * (1.0 - q.y * q.y);
      float edge = smoothstep(w - 0.12, w, abs(q.x));
      float fade = 1.0 - smoothstep(0.3, 0.9, max(fwidth(a), fwidth(ru)));
      vec3 Tu, Tv; uvFrame(vW, vT, N, Tu, Tv);
      N = normalize(N + (Tu * (0.55 - q.y) * 0.6 + Tv * q.x * 0.5) * fade);
      col *= mix(1.0, (0.9 + 0.18 * q.y) * (1.0 - 0.16 * edge), fade);
    } else if (vSh.x < -0.5) {                          // серединка цветка: трубчатые цветочки бугорками по кольцам
      float ru = (1.0 - u) * 9.0, ri = floor(ru);
      float a = v * max(5.0, floor(5.7 * (ri + 0.5))) + 0.5 * mod(ri, 2.0);
      vec2 q = vec2(fract(a) - 0.5, fract(ru) - 0.5);
      float bump = 1.0 - smoothstep(0.12, 0.5, length(q));
      float fade = 1.0 - smoothstep(0.3, 0.9, max(fwidth(a), fwidth(ru)));
      vec3 Tu, Tv; uvFrame(vW, vT, N, Tu, Tv);
      N = normalize(N + (Tv * q.x - Tu * q.y) * bump * 0.9 * fade);
      col *= mix(1.0, 0.78 + 0.34 * bump, fade);
    }
    if (vSh.x > 0.0) {                                  // кора: мягкие пятна и поперечные тёмные чёрточки (как у берёзы)
      float cu = u * 24.0, cv = v * max(4.0, vSh.y * 0.6) + 0.5 * mod(floor(cu), 2.0);
      vec2 id = floor(vec2(cu, cv)), f = fract(vec2(cu, cv)) - 0.5;
      float hs = h11(id.x * 7.13 + id.y * 3.71 + rnd * 11.0);
      float len = 0.18 + 0.28 * hs;
      float dash = (1.0 - smoothstep(0.07, 0.13, abs(f.x))) * (1.0 - smoothstep(len - 0.06, len, abs(f.y))) * step(0.4, hs);
      dash *= 1.0 - smoothstep(0.25, 0.7, max(fwidth(cu), fwidth(cv)));
      float blot = 0.5 + 0.5 * sin(u * 6.0 + sin(v * 12.566 + rnd * 5.0) * 1.5) * sin(v * 18.85 + u * 2.5);
      col *= 1.0 - vSh.x * (0.6 * dash + 0.14 * blot);
    }
    if (vSh2.x > 0.5) {                                 // рёбра кактуса
      float th = v * 2.0 * PI;
      vec2 rs = ribS(th, vSh2.x, abs(vSh.w), vSh2.y);
      // у макушки рёбра сходятся и становятся мельче пикселя — там их рисунок плавно гасим (иначе муар)
      float rf = 1.0 - smoothstep(0.2, 0.55, fwidth(v * vSh2.x));
      if (vSh.w > 0.0) {                                // вдали рёбер в геометрии нет — нормали по профилю
        vec3 Tu, Tv; uvFrame(vW, vT, N, Tu, Tv);
        N = normalize(N * mix(1.0, rs.x, rf) - Tv * rs.y * rf);
      }
      col *= 1.0 - (1.0 - rs.x) * 1.5 * rf;             // ложбинки темнее
      if (vSh2.w > 0.0 && vSh.x <= 0.0 && rf > 0.0) {   // ареолы вместо колючек вдали
        float a = (th - vSh2.y) * vSh2.x / (2.0 * PI);
        float ri = floor(a + 0.5), da = a - ri;
        ri = mod(ri, vSh2.x);
        float b = fract((u - vSh.y) / vSh2.z - 0.5 * mod(ri, 2.0) + 0.5) - 0.5;
        float d = length(vec2(da * 0.7, b));
        col = mix(col, vec3(0.86, 0.82, 0.74), (1.0 - smoothstep(vSh2.w * 0.3, vSh2.w + fwidth(d), d)) * 0.8 * rf);
      }
    }
    gloss = vSh.z;
  }
  vec3 c = shade(col, N, vW, shadowAt(vL), trans, gloss, vPart);
  o = vec4(toSRGB(c), alpha);
  if (uDbg > 0.5) o = vec4(alpha, alpha, alpha, 1.0);
}`;

const DEPTH_FS = `#version 300 es
precision highp float;
${PLANT_IN}
out vec4 o;
${COMMON}
void main() {
  float kind = vK.x;
  if (kind > 0.5 && kind < 1.5) {
    float t, m;
    if ((vSh2.y > 5.9 ? sprayAlpha(vT, vSh, vSh2, vK.y, fwidth(vT), t, m) : bladeAlpha(vT, vSh, vSh2)) < 0.5) discard;
  }
  else if (kind > 1.5 && kind < 2.5 || kind > 3.5) {
    vec3 nl; float m, t;
    if (spriteAlpha(vSh.y, vT, fwidth(vT), vSh, vSh2, vK.y, nl, m, t) < 0.5) discard;
  }
  o = vec4(1.0);
}`;

// ---------- плод-импостер ----------
const IMP_VS = `#version 300 es
${ATTRS_IN}
out vec3 vC; flat out vec4 vUV; flat out vec4 vSh; flat out vec4 vSh2; out vec3 vW; flat out vec3 vCen; flat out vec3 vAx; flat out float vPart;
${WIND}
void main() {
  vec3 C = windOffset(aPos, aNor, aFlex);
  float r = max(aSh.x, aSh.y);
  vec3 V; float rr;
  if (uOrtho > 0.5) { V = uFace; rr = r * 1.03; }
  else { vec3 e = uEye - C; float D = max(length(e), r * 1.05); V = normalize(e); rr = r * D / sqrt(D * D - r * r) * 1.03; }
  vec3 R = cross(vec3(0.0, 1.0, 0.0), V);
  R = length(R) < 1e-3 ? vec3(1.0, 0.0, 0.0) : normalize(R);
  vec3 U = cross(V, R);
  vec3 P = C + (R * aUV.x + U * aUV.y) * rr;
  vC = aCol; vUV = aUV; vSh = aSh; vSh2 = aSh2; vW = P; vCen = C; vAx = normalize(aNor); vPart = aFlex.z;
  gl_Position = (uOrtho > 0.5 ? uLVP : uVP) * vec4(P, 1.0);
}`;
// пересечение луча с эллипсоидом с долями. Возвращает «запас» до силуэта (>0 — попали)
const FRUIT = `
uniform vec3 uEyeI, uFaceI; uniform float uOrthoI;
in vec3 vC; flat in vec4 vUV; flat in vec4 vSh; flat in vec4 vSh2; in vec3 vW; flat in vec3 vCen; flat in vec3 vAx; flat in float vPart;
float fruitHit(out vec3 hit, out vec3 N, out vec3 pe, out float lf) {
  vec3 F = vAx;
  vec3 X = normalize(cross(F, abs(F.y) < 0.95 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0))), Y = cross(F, X);
  vec3 ro = uOrthoI > 0.5 ? vW + uFaceI * 50.0 : uEyeI;
  vec3 rd = uOrthoI > 0.5 ? -uFaceI : normalize(vW - uEyeI);
  vec3 o = ro - vCen;
  float R = vSh.x, H = vSh.y, lN = floor(vSh.z), lD = vSh.z - lN, ph = vUV.w * 6.2832;
  float k = 1.0, s = 0.0, t = 0.0;
  lf = 0.0;
  for (int it = 0; it < 3; it++) {
    float Rk = R * k;
    vec3 oe = vec3(dot(o, X) / Rk, dot(o, Y) / Rk, dot(o, F) / H);
    vec3 de = vec3(dot(rd, X) / Rk, dot(rd, Y) / Rk, dot(rd, F) / H);
    float a = dot(de, de), b = dot(oe, de), c = dot(oe, oe) - 1.0;
    float disc = b * b - a * c;
    t = (-b - sqrt(max(disc, 0.0))) / a;
    s = 1.0 - sqrt(max(0.0, 1.0 - disc / a));
    if (disc < 0.0) s = -(sqrt(max(0.0, 1.0 - disc / a)) - 1.0);
    pe = oe + de * t;
    if (lN < 0.5 || lD <= 0.0) break;
    float phi = atan(pe.y, pe.x), sinT = clamp(length(pe.xy), 0.0, 1.0);
    lf = 1.0 - pow(abs(cos(lN * phi * 0.5 + ph)), 0.6);
    k = 1.0 - lD * lf * pow(sinT, 0.6);
  }
  hit = ro + rd * t;
  float Rk = R * k;
  N = normalize(X * pe.x / Rk + Y * pe.y / Rk + F * pe.z / H);
  if (lN > 0.5 && lD > 0.0) {                           // наклон нормали на склонах долей
    float phi = atan(pe.y, pe.x), sinT = clamp(length(pe.xy), 0.0, 1.0);
    float uu = lN * phi * 0.5 + ph, cu = cos(uu);
    float dlf = 0.3 * lN * pow(max(abs(cu), 0.06), -0.4) * sign(cu) * sin(uu);
    float dk = -lD * dlf * pow(sinT, 0.6);
    N = normalize(N - (-sin(phi) * X + cos(phi) * Y) * dk / max(k, 0.3));
  }
  return s;
}`;
const IMP_FS = `#version 300 es
precision highp float;
uniform mat4 uVPI, uLVPI;
out vec4 o;
${COMMON}
${SHADOW}
${SRGB}
${LIGHT}
${FRUIT}
void main() {
  vec3 hit, N, pe; float lf;
  float s = fruitHit(hit, N, pe, lf);
  float alpha = aa(s, fwidth(s));
  if (alpha < 0.02) discard;
  vec4 clip = uVPI * vec4(hit, 1.0);
  gl_FragDepth = clip.z / clip.w * 0.5 + 0.5;
  vec3 col = mix(vC, vSh2.xyz, clamp(pe.z * 0.5 + 0.5, 0.0, 1.0));
  float lD = vSh.z - floor(vSh.z), dent = fract(vSh.w), gloss = floor(vSh.w) / 20.0;
  col *= 1.0 - 0.3 * lf * lD;
  col *= 1.0 - dent * 0.35 * (1.0 - smoothstep(-1.0, -0.72, pe.z));
  vec3 c = shade(col, N, hit, shadowAt(uLVPI * vec4(hit, 1.0)), 0.25, gloss, vPart);
  o = vec4(toSRGB(c), alpha);
}`;
const IMP_DEPTH_FS = `#version 300 es
precision highp float;
uniform mat4 uVPI, uLVPI;
out vec4 o;
${COMMON}
${FRUIT}
void main() {
  vec3 hit, N, pe; float lf;
  if (fruitHit(hit, N, pe, lf) < 0.0) discard;
  vec4 clip = uLVPI * vec4(hit, 1.0);
  gl_FragDepth = clip.z / clip.w * 0.5 + 0.5;
  o = vec4(1.0);
}`;

// ---------- фон и пол ----------
const BG_VS = `#version 300 es
void main() { vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2)); gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0); }`;
const BG_FS = `#version 300 es
precision highp float;
uniform vec2 uRes;
out vec4 o;
vec3 hx(float r, float g, float b) { return vec3(r, g, b) / 255.0; }
void main() {
  vec2 f = gl_FragCoord.xy / uRes;
  float t = 1.0 - f.y;
  vec3 c0 = hx(138.0, 122.0, 107.0), c1 = hx(168.0, 152.0, 137.0), c2 = hx(196.0, 180.0, 165.0), c3 = hx(212.0, 196.0, 181.0), c4 = hx(216.0, 200.0, 185.0);
  vec3 c = t < 0.25 ? mix(c0, c1, t / 0.25) : t < 0.5 ? mix(c1, c2, (t - 0.25) / 0.25) : t < 0.75 ? mix(c2, c3, (t - 0.5) / 0.25) : mix(c3, c4, (t - 0.75) / 0.25);
  vec2 d = vec2((f.x - 0.25) / 1.2, (t - 1.0) / 0.7);
  c = mix(c, hx(240.0, 230.0, 218.0), 0.55 * (1.0 - clamp(length(d) / 0.6, 0.0, 1.0)));
  o = vec4(c, 1.0);
}`;
// стена-опора позади растения: плоскость z = const, принимает тени
const WALL_VS = `#version 300 es
layout(location=0) in vec3 aPos;
uniform mat4 uVP, uLVP; uniform vec4 uWall;
out vec3 vP; out vec4 vL;
void main() { vec3 p = vec3(aPos.x * uWall.y, aPos.y * uWall.z, uWall.x); vP = p; vL = uLVP * vec4(p, 1.0); gl_Position = uVP * vec4(p, 1.0); }`;
const WALL_FS = `#version 300 es
precision highp float;
in vec3 vP; in vec4 vL;
uniform vec3 uWallCol, uShadowCol; uniform vec4 uWall;
out vec4 o;
${SHADOW}
${SRGB}
void main() {
  vec2 c = floor(vec2(vP.x * 4.0 + 0.5 * mod(floor(vP.y * 8.0), 2.0), vP.y * 8.0));
  float n = fract(sin(dot(c, vec2(12.9898, 78.233))) * 43758.5453);
  vec2 f = abs(fract(vec2(vP.x * 4.0 + 0.5 * mod(floor(vP.y * 8.0), 2.0), vP.y * 8.0)) - 0.5);
  float seam = 1.0 - smoothstep(0.44, 0.49, max(f.x, f.y));
  vec3 col = uWallCol * (0.95 + 0.06 * n) * (0.94 + 0.06 * seam);
  col *= 0.86 + 0.14 * smoothstep(0.0, 0.6, vP.y);
  col = mix(col, uShadowCol, 0.35 * (1.0 - shadowAt(vL)));
  o = vec4(toSRGB(col), 1.0);
}`;
const FLOOR_VS = `#version 300 es
layout(location=0) in vec3 aPos;
uniform mat4 uVP, uLVP; uniform float uR;
out vec2 vP; out vec4 vL;
void main() { vec3 p = aPos * uR; vP = p.xz; vL = uLVP * vec4(p, 1.0); gl_Position = uVP * vec4(p, 1.0); }`;
const FLOOR_FS = `#version 300 es
precision highp float;
in vec2 vP; in vec4 vL;
uniform vec3 uCenter, uEdge, uShadowCol; uniform float uR, uContact, uContactR, uGrid;
out vec4 o;
${SHADOW}
${SRGB}
void main() {
  float r = length(vP);
  float spot = 1.0 - smoothstep(0.0, uR * 0.45, r);
  vec3 col = mix(uEdge, uCenter, spot * spot);
  vec2 g = abs(fract(vP / uGrid - 0.5) - 0.5) / fwidth(vP / uGrid);
  float line = 1.0 - min(min(g.x, g.y), 1.0);
  col = mix(col, col * 0.94, line * spot * 0.5);
  col *= 1.0 - uContact * 0.22 * exp(-r * r / (uContactR * uContactR));
  col = mix(col, uShadowCol, 0.2 * (1.0 - shadowAt(vL)));
  float a = 1.0 - smoothstep(uR * 0.35, uR, r);
  o = vec4(toSRGB(col) * a, a);
}`;

function compile(gl, vs, fs) {
  const mk = (t, s) => {
    const sh = gl.createShader(t); gl.shaderSource(sh, s); gl.compileShader(sh);
    if (!gl.getShaderParameter(sh, gl.COMPILE_STATUS)) throw new Error('Шейдер: ' + gl.getShaderInfoLog(sh));
    return sh;
  };
  const p = gl.createProgram();
  gl.attachShader(p, mk(gl.VERTEX_SHADER, vs)); gl.attachShader(p, mk(gl.FRAGMENT_SHADER, fs)); gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('Программа: ' + gl.getProgramInfoLog(p));
  const u = {};
  const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS);
  for (let i = 0; i < n; i++) { const inf = gl.getActiveUniform(p, i); u[inf.name.replace(/\[0\]$/, '')] = gl.getUniformLocation(p, inf.name); }
  return { p, u };
}

const ATTRS = [['positions', 3], ['normals', 3], ['colors', 3], ['flex', 3], ['uvs', 4], ['shapes', 4], ['shapes2', 4]];

export class Viewer {
  constructor(canvas, opts = {}) {
    this.canvas = canvas;
    const gl = canvas.getContext('webgl2', { antialias: true, alpha: false, premultipliedAlpha: false, preserveDrawingBuffer: !!opts.preserve });
    if (!gl) throw new Error('Браузер не поддерживает WebGL2 — редактору нужна 3D-графика');
    this.gl = gl;
    this.plant = compile(gl, PLANT_VS, PLANT_FS);
    this.depth = compile(gl, PLANT_VS, DEPTH_FS);
    this.imp = compile(gl, IMP_VS, IMP_FS);
    this.impDepth = compile(gl, IMP_VS, IMP_DEPTH_FS);
    this.floor = compile(gl, FLOOR_VS, FLOOR_FS);
    this.bg = compile(gl, BG_VS, BG_FS);
    this.wallP = compile(gl, WALL_VS, WALL_FS);
    this.wallVao = gl.createVertexArray();
    gl.bindVertexArray(this.wallVao);
    const wb = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, wb);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, 0, 0, 1, 0, 0, 1, 1, 0, -1, 0, 0, 1, 1, 0, -1, 1, 0]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);
    gl.bindVertexArray(null);
    this.wall = null;   // { z, w, h } — стена-опора
    this.bgVao = gl.createVertexArray();

    this.vao = gl.createVertexArray();
    this.bufs = ATTRS.map(() => gl.createBuffer());
    this.ibo = gl.createBuffer();
    gl.bindVertexArray(this.vao);
    ATTRS.forEach(([, size], i) => { gl.bindBuffer(gl.ARRAY_BUFFER, this.bufs[i]); gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, size, gl.FLOAT, false, 0, 0); });
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ibo);
    gl.bindVertexArray(null);
    this.count = 0; this.countImp = 0;

    this.floorVao = gl.createVertexArray();
    gl.bindVertexArray(this.floorVao);
    const fb = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, fb);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, 0, -1, 1, 0, -1, 1, 0, 1, -1, 0, -1, 1, 0, 1, -1, 0, 1]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);
    gl.bindVertexArray(null);

    this.shadowSize = opts.shadowSize || 1536;
    this.shadowTex = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, this.shadowTex);
    gl.texStorage2D(gl.TEXTURE_2D, 1, gl.DEPTH_COMPONENT24, this.shadowSize, this.shadowSize);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_MODE, gl.COMPARE_REF_TO_TEXTURE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_FUNC, gl.LEQUAL);
    this.shadowFbo = gl.createFramebuffer();
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.shadowFbo);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, this.shadowTex, 0);
    gl.drawBuffers([gl.NONE]); gl.readBuffer(gl.NONE);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);

    this.L = nrm([-3, 6, 4]);
    this.sky = lin('#fff4e6'); this.ground = lin('#c9b29c'); this.sun = lin('#fff0dc');
    this.floorCenter = lin('#e8dfd3'); this.floorEdge = lin('#d6c6b7'); this.shadowCol = lin('#6b5646');

    this.cam = { az: 0.35, el: 0.22, dist: 6, ty: 1, fov: 38 * Math.PI / 180 };
    this.vel = { az: 0, el: 0 };
    this.bounds = { min: [-0.5, 0, -0.5], max: [0.5, 1, 0.5] };
    this.wind = 1; this.sel = 0; this.selAmt = 0; this.selUntil = 0;
    this.contact = 0;
    this.dpr = Math.min(window.devicePixelRatio || 1, 2);
    this._bindInput();
    this.resize();
    if (window.ResizeObserver) new ResizeObserver(() => this.resize()).observe(canvas);
  }

  resize() {
    const r = this.canvas.getBoundingClientRect();
    const w = Math.max(1, Math.round(r.width * this.dpr)), h = Math.max(1, Math.round(r.height * this.dpr));
    if (this.canvas.width !== w || this.canvas.height !== h) { this.canvas.width = w; this.canvas.height = h; }
  }

  setMesh(B) {
    const gl = this.gl;
    ATTRS.forEach(([key], i) => { gl.bindBuffer(gl.ARRAY_BUFFER, this.bufs[i]); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(B[key]), gl.DYNAMIC_DRAW); });
    const imp = B.indicesImp || [];
    const idx = new Uint32Array(B.indices.length + imp.length);
    idx.set(B.indices, 0); idx.set(imp, B.indices.length);
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ibo);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, idx, gl.DYNAMIC_DRAW);
    this.count = B.indices.length; this.countImp = imp.length;
  }
  setBounds(min, max) { this.bounds = { min: min.slice(), max: max.slice() }; }
  // доля высоты экрана, которую занимает растение (по ней выбирается уровень детализации)
  screenFraction(height = this.bounds.max[1]) {
    const d = Math.max(0.05, this.cam.dist);
    return Math.max(0.01, height) / (2 * d * Math.tan(this.cam.fov / 2));
  }

  fit(min = this.bounds.min, max = this.bounds.max, keepAngles = true) {
    const h = Math.max(0.15, max[1]), w = Math.max(max[0] - min[0], max[2] - min[2], 0.15);
    const asp = this.canvas.width / Math.max(1, this.canvas.height);
    const half = Math.max(h * 0.55, (w * 0.6) / Math.max(0.5, asp));
    this.cam.ty = h * 0.47;
    this.cam.dist = half / Math.tan(this.cam.fov / 2) * 1.08 + w * 0.3;
    if (!keepAngles) { this.cam.az = 0.35; this.cam.el = 0.22; }
  }
  highlight(partIndex, seconds = 1.6) { this.sel = partIndex; this.selUntil = performance.now() + seconds * 1000; }

  _bindInput() {
    const c = this.canvas, pts = new Map();
    let last = null, lastTap = 0;
    c.style.touchAction = 'none';
    const span = () => { const v = [...pts.values()]; return Math.hypot(v[0].x - v[1].x, v[0].y - v[1].y); };
    const mid = () => { const v = [...pts.values()]; return { x: (v[0].x + v[1].x) / 2, y: (v[0].y + v[1].y) / 2 }; };
    c.addEventListener('pointerdown', e => {
      c.setPointerCapture(e.pointerId);
      pts.set(e.pointerId, { x: e.clientX, y: e.clientY });
      last = pts.size === 2 ? { s: span(), m: mid() } : { x: e.clientX, y: e.clientY };
      this.vel.az = this.vel.el = 0;
      this.interacting = true;
      if (pts.size === 1) { const now = performance.now(); if (now - lastTap < 300) this.fit(); lastTap = now; }
      if (this.onInteract) this.onInteract();
    });
    c.addEventListener('pointermove', e => {
      if (!pts.has(e.pointerId)) return;
      pts.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (pts.size === 1 && last && 'x' in last && !(e.buttons & 2) && !e.shiftKey) {
        const dx = e.clientX - last.x, dy = e.clientY - last.y;
        this.vel.az = -dx * 0.008; this.vel.el = dy * 0.006;
        this.cam.az += this.vel.az; this.cam.el = Math.max(-0.05, Math.min(1.45, this.cam.el + this.vel.el));
        last = { x: e.clientX, y: e.clientY };
      } else if (pts.size === 1 && last && 'x' in last) {
        this.cam.ty = Math.max(0, this.cam.ty + (e.clientY - last.y) * this.cam.dist * 0.0022);
        last = { x: e.clientX, y: e.clientY };
      } else if (pts.size === 2 && last && 's' in last) {
        const s = span(), m = mid();
        this.cam.dist = Math.max(0.15, Math.min(80, this.cam.dist * last.s / Math.max(1, s)));
        this.cam.ty = Math.max(0, this.cam.ty + (m.y - last.m.y) * this.cam.dist * 0.0022);
        last = { s, m };
      }
    });
    const up = e => {
      pts.delete(e.pointerId);
      last = pts.size === 1 ? (() => { const v = [...pts.values()][0]; return { x: v.x, y: v.y }; })() : null;
      if (!pts.size) this.interacting = false;
    };
    c.addEventListener('pointerup', up); c.addEventListener('pointercancel', up);
    c.addEventListener('contextmenu', e => e.preventDefault());
    c.addEventListener('wheel', e => {
      e.preventDefault();
      this.cam.dist = Math.max(0.15, Math.min(80, this.cam.dist * Math.exp(e.deltaY * 0.0012)));
      if (this.onInteract) this.onInteract();
    }, { passive: false });
  }

  render(time) {
    const gl = this.gl;
    this.resize();
    if (!this.interacting) {
      this.cam.az += this.vel.az; this.cam.el = Math.max(-0.05, Math.min(1.45, this.cam.el + this.vel.el));
      this.vel.az *= 0.9; this.vel.el *= 0.85;
    }
    const W = this.canvas.width, H = this.canvas.height;
    const { az, el, dist, ty, fov } = this.cam;
    const eye = [Math.sin(az) * Math.cos(el) * dist, ty + Math.sin(el) * dist, Math.cos(az) * Math.cos(el) * dist];
    this.eye = eye;
    const vp = M4.mul(M4.persp(fov, W / H, Math.max(0.01, dist * 0.01), dist * 6 + 30), M4.look(eye, [0, ty, 0]));

    const b = this.bounds;
    const cx = (b.min[0] + b.max[0]) / 2, cz = (b.min[2] + b.max[2]) / 2, cy = Math.max(0, b.max[1]) / 2;
    const rad = Math.max(0.4, Math.hypot(b.max[0] - b.min[0], Math.max(0.1, b.max[1]), b.max[2] - b.min[2]) * 0.62);
    const lp = [cx + this.L[0] * rad * 3, cy + this.L[1] * rad * 3, cz + this.L[2] * rad * 3];
    const lvp = M4.mul(M4.ortho(-rad * 1.35, rad * 1.35, -rad * 1.35, rad * 1.35, rad * 0.5, rad * 6), M4.look(lp, [cx, cy, cz]));
    this.selAmt = Math.max(0, Math.min(1, (this.selUntil - performance.now()) / 400));

    const setCommon = (P, ortho) => {
      gl.uniformMatrix4fv(P.u.uVP, false, vp); gl.uniformMatrix4fv(P.u.uLVP, false, lvp);
      gl.uniform1f(P.u.uTime, time); gl.uniform1f(P.u.uWind, this.wind);
      gl.uniform3fv(P.u.uEye, eye); gl.uniform3fv(P.u.uFace, this.L); gl.uniform1f(P.u.uOrtho, ortho);
      if (P.u.uVPI) {
        gl.uniformMatrix4fv(P.u.uVPI, false, vp); gl.uniformMatrix4fv(P.u.uLVPI, false, lvp);
        gl.uniform3fv(P.u.uEyeI, eye); gl.uniform3fv(P.u.uFaceI, this.L); gl.uniform1f(P.u.uOrthoI, ortho);
      }
    };
    const setLight = P => {
      gl.uniform1f(P.u.uTime2, time);
      gl.uniform3fv(P.u.uL, this.L); gl.uniform3fv(P.u.uSky, this.sky); gl.uniform3fv(P.u.uGround, this.ground); gl.uniform3fv(P.u.uSun, this.sun);
      gl.uniform1f(P.u.uSel, this.sel); gl.uniform1f(P.u.uSelAmt, this.selAmt); gl.uniform1f(P.u.uDbg, this.debug || 0);
      gl.uniform1i(P.u.uShadow, 0);
    };

    // 1. тени
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.shadowFbo);
    gl.viewport(0, 0, this.shadowSize, this.shadowSize);
    gl.clear(gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST); gl.disable(gl.BLEND); gl.disable(gl.CULL_FACE);
    gl.bindVertexArray(this.vao);
    if (this.count) {
      gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(2.0, 4.0);
      gl.useProgram(this.depth.p); setCommon(this.depth, 1);
      gl.drawElements(gl.TRIANGLES, this.count, gl.UNSIGNED_INT, 0);
      gl.disable(gl.POLYGON_OFFSET_FILL);
    }
    if (this.countImp) {
      gl.useProgram(this.impDepth.p); setCommon(this.impDepth, 1);
      gl.drawElements(gl.TRIANGLES, this.countImp, gl.UNSIGNED_INT, this.count * 4);
    }
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);

    // 2. кадр: фон, растение, плоды, пол
    gl.viewport(0, 0, W, H);
    gl.clear(gl.DEPTH_BUFFER_BIT);
    gl.disable(gl.DEPTH_TEST); gl.depthMask(false);
    gl.useProgram(this.bg.p);
    gl.uniform2f(this.bg.u.uRes, W, H);
    gl.bindVertexArray(this.bgVao);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    gl.enable(gl.DEPTH_TEST); gl.depthMask(true);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, this.shadowTex);
    gl.bindVertexArray(this.vao);
    gl.enable(gl.SAMPLE_ALPHA_TO_COVERAGE);
    if (this.count) {
      const P = this.plant;
      gl.useProgram(P.p); setCommon(P, 0); setLight(P);
      gl.drawElements(gl.TRIANGLES, this.count, gl.UNSIGNED_INT, 0);
    }
    if (this.countImp) {
      const P = this.imp;
      gl.useProgram(P.p); setCommon(P, 0); setLight(P);
      gl.drawElements(gl.TRIANGLES, this.countImp, gl.UNSIGNED_INT, this.count * 4);
    }
    gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE);
    if (this.wall) {
      const P = this.wallP;
      gl.useProgram(P.p);
      gl.uniformMatrix4fv(P.u.uVP, false, vp); gl.uniformMatrix4fv(P.u.uLVP, false, lvp);
      gl.uniform4f(P.u.uWall, this.wall.z, this.wall.w, this.wall.h, 0);
      gl.uniform3fv(P.u.uWallCol, lin('#e6ddd0')); gl.uniform3fv(P.u.uShadowCol, this.shadowCol);
      gl.uniform1i(P.u.uShadow, 0);
      gl.bindVertexArray(this.wallVao);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
    }
    const F = this.floor;
    const plantSize = Math.max(0.5, Math.hypot(b.max[0] - b.min[0], b.max[2] - b.min[2]), b.max[1] * 0.6);
    gl.useProgram(F.p);
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.uniformMatrix4fv(F.u.uVP, false, vp); gl.uniformMatrix4fv(F.u.uLVP, false, lvp);
    gl.uniform1f(F.u.uR, Math.max(10, plantSize * 6));
    gl.uniform3fv(F.u.uCenter, this.floorCenter); gl.uniform3fv(F.u.uEdge, this.floorEdge); gl.uniform3fv(F.u.uShadowCol, this.shadowCol);
    gl.uniform1f(F.u.uContact, this.contact); gl.uniform1f(F.u.uContactR, Math.max(0.12, plantSize * 0.09));
    gl.uniform1f(F.u.uGrid, plantSize > 3 ? 1.0 : plantSize > 1.2 ? 0.5 : 0.25);
    gl.uniform1i(F.u.uShadow, 0);
    gl.bindVertexArray(this.floorVao);
    gl.drawArrays(gl.TRIANGLES, 0, 6);
    gl.depthMask(true); gl.disable(gl.BLEND);
    gl.bindVertexArray(null);
  }
}
