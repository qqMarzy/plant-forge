// Plant Forge · форма листа 0.7: контур из лопастей, ушки и выемка у черешка, пальчатые лопасти,
// вырезы и отверстия по боковым жилкам, жилки и рельеф. Та же формула контура — в ядре (LeafShape.cs).
//
// Координаты: u — вдоль жилки от черешка (0) к кончику (1), v — поперёк в долях ширины. Внутри всё считается
// в «физических» долях длины пластины: x = u, y = |v| · asp. Лопасть — повёрнутая копия контура от точки черешка;
// лист — гладкое объединение лопастей. Параметры упакованы по 6 бит в sh2.x, sh2.z и sh3 (см. LeafShape.Pack).
#ifndef PLANTFORGE_LEAF_INCLUDED
#define PLANTFORGE_LEAF_INCLUDED

struct PFLeaf
{
    float A, B, tN, tD, lN, lD, notch;
    float asp, acumen, relief;
    float veinN, cotA, sinA, veinCurve;
    float thA, thB, xb, K, tauT;          // веер жилок у основания: угол наверху и у черешка, длина веера, масштаб, длина края
    float heart, hShape, hAng, sinus;
    float palm, spread, pDepth, pLen;
    float sN, sDepth, sWidth, jitter;
    float hN, hSize, hPos, hElong;
    float rnd;
};

float pfF6(float c, float m) { return pfmod(floor(c / m), 64.0) / 63.0; }

PFLeaf pfLeafDecode(float4 sh, float4 sh2, float4 sh3, float rnd)
{
    PFLeaf L;
    L.A = sh.x; L.B = sh.y;
    L.tN = floor(sh.z); L.tD = sh.z - L.tN;
    L.lN = floor(sh.w); L.lD = sh.w - L.lN;
    float c1 = -sh2.x - 1.0;
    L.notch = pfF6(c1, 1.0);
    L.veinN = pfmod(floor(c1 / 64.0), 64.0);
    float va = radians(lerp(10.0, 85.0, pfF6(c1, 4096.0)));
    L.sinA = sin(va); L.cotA = cos(va) / L.sinA;
    L.veinCurve = pfF6(c1, 262144.0);
    float c2 = -sh2.z - 1.0;
    L.heart = pfF6(c2, 1.0); L.hShape = pfF6(c2, 64.0);
    L.hAng = radians(100.0 * pfF6(c2, 4096.0)); L.sinus = pfF6(c2, 262144.0);
    L.asp = pfmod(sh3.x, 1024.0) / 1023.0 * 2.0;
    L.acumen = pfF6(sh3.x, 1024.0); L.relief = pfF6(sh3.x, 65536.0);
    L.palm = pfmod(sh3.y, 8.0); L.spread = radians(lerp(15.0, 150.0, pfF6(sh3.y, 8.0)));
    L.pDepth = pfF6(sh3.y, 512.0); L.pLen = lerp(0.2, 1.2, pfF6(sh3.y, 32768.0));
    L.sN = pfmod(sh3.z, 32.0); L.sDepth = pfF6(sh3.z, 32.0); L.sWidth = pfF6(sh3.z, 2048.0); L.jitter = pfF6(sh3.z, 131072.0);
    L.hN = pfmod(sh3.w, 32.0); L.hSize = pfF6(sh3.w, 32.0); L.hPos = pfF6(sh3.w, 2048.0); L.hElong = pfF6(sh3.w, 131072.0);
    L.rnd = rnd;
    // веер: нижние жилки расходятся от черешка, у сердцевидного листа — назад, в ушки
    L.thA = va;
    if (L.heart > 0.0)
    {
        float psi = L.sinus * 1.3;
        L.thB = L.hShape > 0.0 ? PF_PI - psi * 0.6 - L.hAng : PF_PI - psi * 0.9 - 0.3;
        L.xb = 0.12 + 0.18 * L.heart; L.K = 0.2 + 0.35 * L.heart;
    }
    else { L.thB = min(va + 0.35, 1.45); L.xb = 0.15; L.K = 0.12; }
    L.thB = max(L.thB, va);
    L.tauT = L.sinA + L.K * (L.thB - L.thA);
    return L;
}

// контур одной лопасти: полуширина в долях её ширины, u — вдоль лопасти 0…1
float pfCoreS(float u, float A, float B, float acu, float tN, float tD, float lN, float lD)
{
    if (u <= 0.0 || u >= 1.0) return 0.0;
    float s = pow(max(0.0, sin(PF_PI * pow(u, A))), B);
    if (acu > 0.0) s *= 1.0 - acu * 0.82 * smoothstep(0.5, 0.93, u);           // оттянутый кончик
    if (tN > 0.5 && tD > 0.0) s *= 1.0 - tD * 0.6 * pow(1.0 - frac(u * tN), 1.5) * smoothstep(0.0, 0.12, u) * (1.0 - smoothstep(0.9, 1.0, u));
    if (lN > 0.5 && lD > 0.0) s *= 1.0 - lD * (0.5 + 0.5 * cos(2.0 * PF_PI * u * lN)) * (1.0 - smoothstep(0.82, 1.0, u));
    return s;
}

// лопасть из точки черешка под углом (c, s), длина ln, полуширина asp·ln; off — сдвиг начала назад (ушки)
// возвращает «расстояние» до края в долях длины пластины (плюс — внутри), loc — точка в долях лопасти
float pfLobeD(float2 p, float c, float s, float ln, float asp, float A, float B, float acu, float tN, float lN, PFLeaf L, float off, out float2 loc)
{
    float px = p.x + off;
    float x = (px * c + p.y * s) / ln, y = (-px * s + p.y * c) / ln;
    loc = float2(x, y);
    if (x > 0.0 && x < 1.0) return (pfCoreS(x, A, B, acu, tN, L.tD, lN, L.lD) * asp - abs(y)) * ln;
    float dx = min(x, 0.0) + max(x - 1.0, 0.0);
    return -sqrt(dx * dx + y * y) * ln - 1e-3;
}
float pfSmax(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return max(a, b) + h * h * k * 0.25; }
// сектор вокруг черешка (перепонка между лопастями)
float pfSector(float2 p, float R, float thW)
{
    float r = length(p), th = atan2(p.y, p.x);
    return min(R - r, r * sin(clamp(thW - th, -1.5707963, 1.5707963)));
}
// выемка у черешка: клин назад с полууглом psi (плюс — снаружи клина); у черешка уже, дальше шире —
// внутренние края ушек выпуклые, а не срезаны по линейке
float pfWedge(float2 p, float psi)
{
    float r = length(p), ph = PF_PI - atan2(p.y, p.x);
    float ps = psi * (0.55 + 0.9 * r / (r + 0.15));
    return r * sin(clamp(ph - ps, -1.5707963, 1.5707963));
}
float pfSmin(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }

// лопасть, в которой лежит точка: x, y — в долях лопасти, ln — длина, asp — полуширина, x0 — где черешок, A, B — контур
struct PFLobe { float x, y, ln, asp, x0, A, B, acu; };
void pfTake(inout PFLobe dom, inout float best, float dk, float2 loc, float ln, float asp, float x0, float A, float B, float acu)
{
    if (dk <= best) return;
    best = dk; dom.x = loc.x; dom.y = loc.y; dom.ln = ln; dom.asp = asp; dom.x0 = x0; dom.A = A; dom.B = B; dom.acu = acu;
}

// весь лист: «расстояние» до края в долях длины пластины (плюс — внутри) и лопасть точки
float pfLeafD(float2 p, PFLeaf L, out PFLobe dom)
{
    float2 loc;
    float bb = L.heart * 0.45, ln0 = 1.0 + bb;
    float d = pfLobeD(p, 1.0, 0.0, ln0, L.asp / ln0, L.A, L.B, L.acumen, L.tN, L.lN, L, bb, loc);
    float best = -1e9;
    dom = (PFLobe)0;
    pfTake(dom, best, d, loc, ln0, L.asp / ln0, bb / ln0, L.A, L.B, L.acumen);
    const float k = 0.05;
    if (L.palm > 0.5)
    {
        [loop] for (int i = 1; i <= 4; i++)
        {
            if (i > L.palm) break;
            float f = i / L.palm, th = L.spread * f, ln = lerp(1.0, L.pLen, f), asp = L.asp * 0.9 / ln;
            float dk = pfLobeD(p, cos(th), sin(th), ln, asp, L.A, L.B, L.acumen, L.tN * ln, L.lN, L, 0.0, loc);
            pfTake(dom, best, dk, loc, ln, asp, 0.0, L.A, L.B, L.acumen);
            d = pfSmax(d, dk, k);
        }
        d = pfSmax(d, pfSector(p, (1.0 - L.pDepth) * 0.6 * min(1.0, L.pLen), min(L.spread + 0.45, PF_PI - 0.2)), k);
    }
    if (L.heart > 0.0)
    {
        float psi = L.sinus * 1.3;
        if (L.hShape > 0.0)                               // острые ушки: стреловидный, копьевидный лист
        {
            float th = PF_PI - psi * 0.6 - L.hAng, ln = L.heart * 0.5 * (1.0 + 1.1 * L.hShape), asp = 0.5 - 0.25 * L.hShape;
            float Bb = 0.7 + 0.9 * L.hShape;
            float dk = pfLobeD(p, cos(th), sin(th), ln, asp, 0.5757, Bb, 0.0, L.tN * ln, 0.0, L, 0.0, loc);
            pfTake(dom, best, dk, loc, ln, asp, 0.0, 0.5757, Bb, 0.0);
            d = pfSmax(d, dk, k * 0.6);
        }
        if (psi > 0.0) d = pfSmin(d, pfWedge(p, psi), 0.04);   // скруглённые уголки ушек
    }
    return d;
}

// сетка боковых жилок: начало и шаг по координате края tn (0 — черешок, 1 — кончик)
void pfLeafGrid(PFLeaf L, out float t0, out float sp)
{
    if (L.veinN > 0.5) { t0 = 0.02; sp = 0.96 / L.veinN; }
    else if (L.sN > 0.5) { t0 = 0.05; sp = 0.9 / L.sN; }
    else { t0 = 0.02; sp = 0.12; }
}

// угол боковой жилки, выходящей из точки m средней жилки (0 — черешок, 1 — кончик)
float pfVeinTheta(float m, PFLeaf L) { return lerp(L.thB, L.thA, smoothstep(0.0, L.xb, m)); }

// точка в системе боковых жилок своей лопасти (всё в долях длины пластины):
// tn — координата жилки вдоль края, sP — путь от средней жилки вдоль боковой, Sm — длина боковой жилки до края,
// J — шаг между жилками здесь на единицу tn, Jw — то же для ширины разрезов, Y — от средней жилки, xl — вдоль лопасти
struct PFLocal { float tn, sP, Sm, J, Jw, Y, hw, ts, xl; };
PFLocal pfLeafLocal(PFLobe dom, PFLeaf L)
{
    PFLocal Q;
    Q.ts = (1.0 - dom.x0) * dom.ln;
    Q.Y = abs(dom.y) * dom.ln;
    Q.hw = pfCoreS(dom.x, dom.A, dom.B, dom.acu, 0.0, 0.0, 0.0, 0.0) * dom.asp * dom.ln;
    float xn = (dom.x - dom.x0) / max(1.0 - dom.x0, 1e-4), yn = Q.Y / max(Q.ts, 1e-4);
    Q.xl = xn;
    float xc = xn - L.veinCurve * 1.6 * yn * yn;             // жилки у края загибаются к кончику
    // из какой точки средней жилки выходит боковая жилка через эту точку (угол растёт к основанию — веер)
    // деление пополам, а в конце — хорда по значениям на краях: корень гладкий, без ступенек от деления
    // (ступеньки давали рябь точками у рельефа и рваные жилки)
    float lo = -0.05, hi = 1.3;
    float glo = atan2(yn, xc - lo) - pfVeinTheta(lo, L), ghi = atan2(yn, xc - hi) - pfVeinTheta(hi, L);
    [unroll] for (int k = 0; k < 8; k++)
    {
        float m = 0.5 * (lo + hi), g = atan2(yn, xc - m) - pfVeinTheta(m, L);
        if (g > 0.0) { hi = m; ghi = g; } else { lo = m; glo = g; }
    }
    float xo = lo + (hi - lo) * saturate(-glo / max(ghi - glo, 1e-6));
    float s = length(float2(xc - xo, yn)), th = pfVeinTheta(xo, L);
    float tt = saturate(xo / L.xb), dth = abs((L.thA - L.thB) * 6.0 * tt * (1.0 - tt) / L.xb);
    float kk = L.tauT * Q.ts / (L.sinA + L.K * dth);
    Q.J = (sin(th) + s * dth) * kk;
    Q.Jw = (sin(th) + 0.3 * s * dth) * kk;
    Q.tn = (L.sinA * xo + L.K * (L.thB - th)) / L.tauT;
    Q.sP = s * Q.ts;
    Q.Sm = Q.sP + max(Q.hw - Q.Y, 0.0) / max(sin(th), 0.4);
    return Q;
}

// вырезы и отверстия: «расстояние» до них (минус — внутри выреза)
float pfLeafCuts(PFLocal Q, PFLeaf L, float side)
{
    float res = 1e3;
    if (L.sN > 0.5 && L.sDepth > 0.0)
    {
        float sp = 0.9 / L.sN, f = (Q.tn - 0.05) / sp, i = clamp(floor(f), 0.0, L.sN - 1.0);
        float e = (f - i - 0.5) * sp * Q.J;
        float xcI = 0.05 + (i + 0.5) * sp;
        float dep = min(L.sDepth * (1.0 - L.jitter * 0.55 * h11(i * 7.31 + side * 3.17 + L.rnd * 91.7)), 0.92) * (0.55 + 0.45 * smoothstep(0.0, 0.2, xcI));
        float a = Q.sP - (1.0 - dep) * Q.Sm;
        float w0 = L.sWidth * sp * Q.Jw * 0.5 * (1.0 + L.jitter * 0.4 * (h11(i * 3.7 + side * 9.1 + L.rnd * 13.3) - 0.5));
        w0 = min(w0, (1.0 - dep) * Q.Sm * 2.5);
        float w = w0 * (0.25 + pow(saturate(a / max(dep * Q.Sm, 1e-4)), 1.2));
        res = min(res, a > 0.0 ? abs(e) - w : length(float2(a, e)) - w0 * 0.25);
    }
    if (L.hN > 0.5 && L.hSize > 0.0)
    {
        float sp = 0.9 / L.hN, f = (Q.tn - 0.05) / sp, j = clamp(floor(f), 0.0, L.hN - 1.0);
        float e = (f - j - 0.5) * sp * Q.J;
        float xcJ = 0.05 + (j + 0.5) * sp;
        float size = L.hSize * (1.0 - L.jitter * 0.6 * h11(j * 5.17 + side * 7.7 + L.rnd * 37.1)) * smoothstep(0.04, 0.14, xcJ);
        float rb = min(size * sp * Q.Jw * 0.45, Q.Sm * 0.25);
        float sc = Q.Sm * lerp(0.18, 0.82, L.hPos);
        float ra = min(min(rb * (1.0 + 2.5 * L.hElong), Q.Sm * 0.4), sc * 0.8);
        float a = Q.sP - sc;
        float dh = (length(float2(a / max(ra, 1e-5), e / max(rb, 1e-5))) - 1.0) * min(ra, rb);
        if (h11(j * 2.3 + side * 4.4 + L.rnd * 7.7) < L.jitter * 0.25) dh = 1e3;
        res = min(res, dh);
    }
    return res;
}

// прозрачность пластины 0.7 (для теней и глубины — без жилок)
float bladeAlphaV2(float2 uv, float4 sh, float4 sh2, float4 sh3, float rnd)
{
    PFLeaf L = pfLeafDecode(sh, sh2, sh3, rnd);
    float2 p = float2(uv.x, abs(uv.y) * L.asp);
    PFLobe dom;
    float d = pfLeafD(p, L, dom);
    if (L.sN > 0.5 || L.hN > 0.5) d = min(d, pfLeafCuts(pfLeafLocal(dom, L), L, uv.y < 0.0 ? -1.0 : 1.0));
    float a = aa(d, fwidth(p.x) + fwidth(p.y));
    if (L.notch > 0.0)
    {
        float s = pfCoreS(uv.x, L.A, L.B, L.acumen, 0.0, 0.0, 0.0, 0.0);
        a *= aa((1.0 - L.notch * 0.35 * (1.0 - abs(uv.y) / max(s, 1e-3))) - uv.x, fwidth(uv.x));
    }
    return a;
}

// всё для цвета: прозрачность, жилки (0…1), положение поперёк (0 — жилка, 1 — край) и рельеф:
// rel = (dh/dfv, dh/dY, fv, Y) — высота (в долях длины пластины) через гладкие координаты; градиент по экрану
// считается по ним (цепное правило), а не ddx(h) — иначе нормаль «рябит» квадратиками 2×2 пикселя
void pfLeafEval(float2 uv, float4 sh, float4 sh2, float4 sh3, float rnd, float legacyVeins,
                out float alpha, out float vein, out float4 rel, out float yr)
{
    PFLeaf L = pfLeafDecode(sh, sh2, sh3, rnd);
    float side = uv.y < 0.0 ? -1.0 : 1.0;
    float2 p = float2(uv.x, abs(uv.y) * L.asp);
    PFLobe dom;
    float d = pfLeafD(p, L, dom);
    PFLocal Q = pfLeafLocal(dom, L);
    if (L.sN > 0.5 || L.hN > 0.5) d = min(d, pfLeafCuts(Q, L, side));
    alpha = aa(d, fwidth(p.x) + fwidth(p.y));
    if (L.notch > 0.0)
    {
        float s = pfCoreS(uv.x, L.A, L.B, L.acumen, 0.0, 0.0, 0.0, 0.0);
        alpha *= aa((1.0 - L.notch * 0.35 * (1.0 - abs(uv.y) / max(s, 1e-3))) - uv.x, fwidth(uv.x));
    }
    yr = saturate(Q.Y / max(Q.hw, 1e-4));
    float yv = saturate(Q.sP / max(Q.Sm, 1e-4));            // доля пути вдоль боковой жилки: 0 — у средней, 1 — у края
    // боковые жилки
    float t0, sp; pfLeafGrid(L, t0, sp);
    float fv = (Q.tn - t0) / sp;
    float dist = abs(frac(fv + 0.5) - 0.5) * sp * Q.J;
    float wv = (0.0016 + 0.0028 * (1.0 - yv)) * Q.ts;
    float lat = (1.0 - smoothstep(wv, wv + fwidth(dist) + 1e-5, dist)) * smoothstep(0.04, 0.12, yv) * (1.0 - smoothstep(0.86, 0.97, yv))
              * smoothstep(t0 - 0.02, t0 + 0.01, Q.tn) * (1.0 - smoothstep(0.93, 0.99, Q.tn));
    float midW = (0.0035 + 0.0075 * (1.0 - saturate(Q.xl))) * Q.ts;
    float mid = (1.0 - smoothstep(midW, midW + fwidth(Q.Y) + 1e-5, Q.Y)) * smoothstep(-0.02, 0.02, Q.xl) * (1.0 - smoothstep(0.88, 1.0, Q.xl));
    vein = max(mid, lat * 0.6) * legacyVeins;
    // рельеф: пластина вздута между боковыми жилками (h ~ sin² по fv), у средней жилки — желобок (по Y)
    rel = float4(0.0, 0.0, fv, Q.Y);
    if (L.relief > 0.0)
    {
        float ph = frac(fv);
        float env = smoothstep(0.03, 0.2, yv) * (1.0 - smoothstep(0.82, 1.0, yv)) * smoothstep(t0, t0 + 0.06, Q.tn);
        float gw = 2.5 * midW, tg = saturate(Q.Y / gw);
        rel.x = L.relief * 0.16 * sp * Q.J * env * PF_PI * sin(2.0 * PF_PI * ph);
        rel.y = L.relief * 0.5 * midW * 6.0 * tg * (1.0 - tg) / gw;
    }
}

#endif
