// ============================================================================
//  Plant Forge · общий код шейдеров растения (перенос шейдеров веб-редактора)
//  Мелкую форму — контур листа, зубчики, лопасти, рисунки карточек — рисует
//  шейдер, а не полигоны. Карточки и ленты разворачиваются к камере (в тенях —
//  к свету) в вершинном шейдере, ветер тоже считается здесь.
// ============================================================================
#ifndef PLANTFORGE_COMMON_INCLUDED
#define PLANTFORGE_COMMON_INCLUDED

#define PF_PI 3.14159265

// Поверхность органа (группа «Поверхность» конструктора) приходит в альфе цвета вершины:
// −(1 + блеск + 64·чёткость + 4096·бархат + 262144·мягкость), каждое 0…63. Старые меши — альфа 1.
// Возвращает (блеск, чёткость блика, бархат, мягкость); x < 0 — данных нет (старый меш).
float4 PFSurfDecode(float a)
{
    if (a >= 0.0) return float4(-1.0, 0.5, 0.0, 0.0);
    float p = -a - 1.0;
    float m = floor(p / 262144.0); p -= m * 262144.0;
    float v = floor(p / 4096.0); p -= v * 4096.0;
    float s = floor(p / 64.0); p -= s * 64.0;
    return float4(p, s, v, m) / 63.0;
}

struct PFAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 color      : COLOR;
    float4 uv0        : TEXCOORD0;   // u, v, вид поверхности, случайное число органа
    float3 flex       : TEXCOORD1;   // рычаг ветра, трепет, номер части
    float4 sh         : TEXCOORD2;   // параметры формы
    float4 sh2        : TEXCOORD3;   // ещё параметры / второй цвет
    float4 sh3        : TEXCOORD7;   // форма листа 0.7: пальчатые лопасти, вырезы, отверстия (упаковано)
    // плавный рост: та же вершина в возрасте «сейчас» (меш хранит форму «на вырост»)
    float4 morph0     : TEXCOORD4;   // положение; w = 2 — данные есть
    float4 morph1     : TEXCOORD5;   // нормаль; w — первый размер (карточка: полуширина, плод: радиус, лента: радиус)
    float4 morph2     : TEXCOORD6;   // u, рычаг ветра, трепет; w — второй размер (карточка: полувысота, плод: высота)
};

// Доля перехода от формы «сейчас» к форме «на вырост» (0…1). Unity 6.3+: значение рендерера (16 бит),
// батчинг SRP сохраняется; раньше — _PFMorph через MaterialPropertyBlock.
float PFMorphT()
{
    uint u = asuint(unity_RenderingLayer.y);
    return saturate(max((float)(u & 0xFFFFu) / 65535.0, _PFMorph));
}

// Плавный рост: вершина идёт по прямой от положения «сейчас» к положению «на вырост»; вместе с ней —
// нормаль, длина дуги (кора), рычаг ветра и размеры карточек, лент и плодов. Рывков на пересборках нет.
void PFApplyMorph(inout PFAttributes v)
{
    if (abs(v.morph0.w - 2.0) > 0.5) return;
    float t = PFMorphT();
    v.positionOS.xyz = lerp(v.morph0.xyz, v.positionOS.xyz, t);
    float3 n = lerp(v.morph1.xyz, v.normalOS, t);
    v.normalOS = dot(n, n) > 1e-12 ? normalize(n) : v.normalOS;
    v.uv0.x = lerp(v.morph2.x, v.uv0.x, t);
    v.flex.xy = lerp(v.morph2.yz, v.flex.xy, t);
    float kind = v.uv0.z;
    if (kind > 1.5 && kind < 2.5) { v.sh.x = lerp(v.morph1.w, v.sh.x, t); v.sh.z = lerp(v.morph2.w, v.sh.z, t); }
    else if (kind > 2.5 && kind < 3.5) v.sh.x = lerp(v.morph1.w, v.sh.x, t);
    else if (kind > 4.5) { v.sh.x = lerp(v.morph1.w, v.sh.x, t); v.sh.y = lerp(v.morph2.w, v.sh.y, t); }
}

struct PFVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    float3 color      : TEXCOORD2;
    float2 uv         : TEXCOORD3;
    nointerpolation float2 kindRnd : TEXCOORD4;
    nointerpolation float4 sh  : TEXCOORD5;
    nointerpolation float4 sh2 : TEXCOORD6;
    float3 R          : TEXCOORD7;
    float3 U          : TEXCOORD8;
    float3 V          : TEXCOORD9;
    float4 extra      : TEXCOORD10;  // xyz — точка для тени (у карточек — их центр), w — туман
    nointerpolation float2 part : TEXCOORD11;      // x — номер части, y — код поверхности органа
    nointerpolation float4 sh3 : TEXCOORD12;       // форма листа 0.7
};

float pfmod(float x, float y) { return x - y * floor(x / y); }
float h11(float x) { return frac(sin(x * 127.1 + 311.7) * 43758.5453); }
float aa(float d, float w) { return saturate(d / max(w, 1e-6) + 0.5); }

// контур пластины: та же формула, что Emit.BladeOutline в ядре
float bladeOutline(float u, float4 sh, float4 sh2)
{
    if (u < 0.0 || u > 1.0) return 0.0;
    float s = pow(max(0.0, sin(PF_PI * pow(max(u, 1e-4), sh.x))), sh.y);
    float heart = sh2.z;
    if (heart > 0.0) s = max(s, heart * sqrt(max(0.0, sin(PF_PI * min(1.0, (u + 0.03) / 0.55)))) * (1.0 - smoothstep(0.2, 0.6, u)));
    float tN = floor(sh.z), tD = sh.z - tN;
    if (tN > 0.5 && tD > 0.0) s *= 1.0 - tD * 0.6 * pow(1.0 - frac(u * tN), 1.5) * smoothstep(0.0, 0.12, u) * (1.0 - smoothstep(0.9, 1.0, u));
    float lN = floor(sh.w), lD = sh.w - lN;
    if (lN > 0.5 && lD > 0.0) s *= 1.0 - lD * (0.5 + 0.5 * cos(2.0 * PF_PI * u * lN)) * (1.0 - smoothstep(0.82, 1.0, u));
    return s;
}
float bladeAlpha(float2 uv, float4 sh, float4 sh2)
{
    float u = uv.x, av = abs(uv.y);
    float2 fw = fwidth(uv);
    float s = bladeOutline(u, sh, sh2);
    float a = aa(s - av, fw.y + abs(ddx(s)) + abs(ddy(s)));
    if (sh2.x > 0.0) a *= aa((1.0 - sh2.x * 0.35 * (1.0 - av / max(s, 1e-3))) - u, fw.x);              // выемка на кончике
    if (sh2.z > 0.0) a *= max(aa(av - sh2.z * 0.22 * (1.0 - u / 0.14), fw.y), aa(u - 0.14, fw.x));      // вырез у черешка
    return a;
}
#include "Packages/com.qqmarzy.plantforge/Runtime/Shaders/PlantForgeLeaf.hlsl"

// веточка-карточка: n листочков поочерёдно по сторонам стебелька + верхний листочек
float sprayAlpha(float2 uv, float4 sh, float4 sh2, float rnd, float2 fw, out float tone, out float mid)
{
    float n = floor(sh.x), asp = max(sh.y, 0.3);
    float4 lf = float4(log(0.5) / log(clamp(frac(sh.x), 0.15, 0.85)), sh2.x, sh.z, 0.0);
    float2 P = float2(uv.x * asp, uv.y);
    float px = max(fw.x * asp, fw.y);
    float th = 0.85, L = 0.95 / sin(th), W = L * sh.w, side = n - 1.0, tl = min(1.3, asp * 0.4);
    float a = aa(0.035 - abs(P.y), px) * step(P.x, asp - tl * 0.6);
    tone = 0.75; mid = a;
    [loop] for (int k = 0; k < 15; k++)
    {
        float fk = (float)k;
        if (fk >= side) break;
        float t = (fk + 0.5) / side, sg = pfmod(fk, 2.0) < 0.5 ? 1.0 : -1.0;
        float sc = 0.7 + 0.3 * sin(PF_PI * (0.15 + 0.85 * t));
        float2 d = float2(cos(th), sg * sin(th));
        float2 q = P - float2(lerp(0.04 * asp, max(0.04 * asp, asp - L * cos(th) * sc - tl * 0.35), t), 0.0);
        float al = dot(q, d), bl = q.x * d.y - q.y * d.x, Lk = L * sc;
        if (al > 0.0 && al < Lk)
        {
            float w = W * sc * bladeOutline(al / Lk, lf, float4(0, 0, 0, 0));
            float ai = aa(w - abs(bl), px);
            if (ai > a) { a = ai; tone = 0.86 + 0.26 * h11(fk * 3.7 + rnd * 17.0); mid = 1.0 - smoothstep(0.0, 0.14, abs(bl) / max(w, 1e-3)); }
        }
    }
    float2 q2 = P - float2(asp - tl, 0.0);
    if (q2.x > 0.0 && q2.x < tl)
    {
        float w = W * (tl / L) * bladeOutline(q2.x / tl, lf, float4(0, 0, 0, 0));
        float ai = aa(w - abs(q2.y), px);
        if (ai > a) { a = ai; tone = 0.92 + 0.16 * h11(rnd * 23.0); mid = 1.0 - smoothstep(0.0, 0.14, abs(q2.y) / max(w, 1e-3)); }
    }
    return a;
}
// профиль рёбер кактуса: (s, ds/dθ)
float2 ribS(float th, float ribs, float depth, float phase)
{
    float a = ribs * (th - phase);
    float f = max(1e-3, 0.5 + 0.5 * cos(a));
    return float2(1.0 - depth * (1.0 - pow(f, 0.7)), depth * 0.7 * pow(f, -0.3) * (-0.5 * ribs * sin(a)));
}
// направления роста u и v по поверхности — по производным, без касательных
void uvFrame(float3 p, float2 uv, float3 N, out float3 Tu, out float3 Tv)
{
    float3 dp1 = ddx(p), dp2 = ddy(p);
    float2 d1 = ddx(uv), d2 = ddy(uv);
    float3 a = cross(dp2, N), b = cross(N, dp1);
    float sg = dot(dp1, a) < 0.0 ? -1.0 : 1.0;
    Tu = (a * d1.x + b * d2.x) * sg; Tv = (a * d1.y + b * d2.y) * sg;
    Tu *= rsqrt(max(dot(Tu, Tu), 1e-24)); Tv *= rsqrt(max(dot(Tv, Tv), 1e-24));
}
// рисунки карточек. p — точка на карточке (-1..1), pw — размер пикселя в этих единицах
float spriteAlpha(float type, float2 p, float2 pw, float4 sh, float4 sh2, float rnd, out float3 nl, out float mixC, out float tone)
{
    nl = float3(0, 0, 1); mixC = 0.0; tone = 1.0;
    float t = pfmod(type, 16.0);
    float pm = max(pw.x, pw.y);
    if (t < 0.5)                                         // ягода / бутон
    {
        float r = length(p);
        nl = float3(p, sqrt(max(0.0, 1.0 - r * r)));
        return aa(1.0 - r, pm);
    }
    if (t < 1.5)                                         // колосок: зёрна веером + ости
    {
        float n = max(1.0, floor(sh.w)), awnF = frac(sh.w);
        float gTop = 1.0 - 2.0 * awnF, gh = (gTop + 1.0) * 0.5, hn = (n - 1.0) * 0.5;
        float ax = 0.36 + 0.12 / n, ay = gh * 0.95;
        float best = 9.0, a = 0.0, awn = 0.0;
        [loop] for (int i = 0; i < 6; i++)
        {
            if ((float)i >= n) break;
            float side = hn > 0.0 ? ((float)i - hn) / hn : 0.0;
            float2 c = float2(side * 0.48, -1.0 + gh * (1.0 - 0.18 * abs(side)));
            float ang = -side * 0.42, ca = cos(ang), sa = sin(ang);
            float2 q = p - c; q = float2(ca * q.x + sa * q.y, -sa * q.x + ca * q.y);
            float2 e = q / float2(ax, ay);
            float d = 1.0 - dot(e, e);
            float ai = aa(d * 0.5 * min(ax, ay), pm);
            if (ai > 0.0 && abs(side) < best) { best = abs(side); nl = normalize(float3(e.x, e.y * 0.5, sqrt(max(d, 0.0)) + 0.2)); tone = 0.92 + 0.16 * h11((float)i + rnd * 31.0); }
            a = max(a, ai);
            if (awnF > 0.0)                              // ость от кончика зерна вверх
            {
                float2 tip = c + float2(-sa, ca) * ay;
                float2 dir = normalize(float2(side * 0.16, 1.0));
                float2 w = p - tip; float along = dot(w, dir), len = 1.0 - tip.y;
                float dist = abs(w.x * dir.y - w.y * dir.x);
                if (along > 0.0 && along < len) awn = max(awn, aa(0.035 * (1.0 - along / len) + 0.012 - dist, pw.x));
            }
        }
        if (a < 0.5 && awn > a) { mixC = 1.0; nl = float3(0.0, 0.25, 1.0); tone = 1.0; return awn; }
        return a;
    }
    if (t < 2.5)                                         // пучок колючек (звёздочка) + опушка
    {
        float n = floor(sh.w), r = length(p), ar = sh2.w, a = 0.0;
        if (r < ar) { mixC = -1.0; nl = normalize(float3(p / ar * 0.7, 1.0)); return aa(ar - r, pm); }
        [loop] for (int i = 0; i < 16; i++)
        {
            if ((float)i >= n) break;
            float fi = (float)i;
            float ang = (fi + 0.5 * h11(fi + rnd * 17.0)) / n * 2.0 * PF_PI;
            float2 dir = float2(cos(ang), sin(ang));
            float len = 0.62 + 0.38 * h11(fi * 3.1 + rnd * 29.0);
            float along = dot(p, dir), dist = abs(p.x * dir.y - p.y * dir.x);
            if (along > 0.0 && along < len)
            {
                float ai = aa(0.05 * (1.0 - along / len) + 0.01 - dist, pm);
                if (ai > a) { a = ai; mixC = along / len; nl = normalize(float3(dir * 0.25, 1.0)); }
            }
        }
        return a;
    }
    if (t < 3.5)                                         // игла вдоль карточки
    {
        float y = p.y * 0.5 + 0.5, w = 0.9 * (1.0 - y) + 0.1;
        mixC = y * y;
        nl = float3(p.x / w, 0.0, sqrt(max(0.0, 1.0 - p.x * p.x / (w * w))));
        return aa(w - abs(p.x), pw.x) * aa(1.0 - y, pw.y);
    }
    if (t < 4.5)                                         // облако листвы: листья в круге
    {
        float n = max(3.0, floor(sh.w)), ls = frac(sh.w) * 2.0 + 0.2;
        float a = 0.0;
        [loop] for (int i = 0; i < 12; i++)
        {
            if ((float)i >= n) break;
            float fi = (float)i;
            float sz = min(ls * (0.42 + 0.18 * h11(fi * 2.9 + rnd)), 0.45);
            float ra = sqrt(h11(fi * 1.7 + rnd * 13.0)) * (0.97 - sz), an = h11(fi * 5.3 + rnd * 7.0) * 2.0 * PF_PI;
            float2 c = float2(cos(an), sin(an)) * ra;
            float ang = h11(fi * 9.1 + rnd * 3.0) * 2.0 * PF_PI;
            float2 q = p - c; q = float2(cos(ang) * q.x + sin(ang) * q.y, -sin(ang) * q.x + cos(ang) * q.y) / sz;
            float u = q.y * 0.5 + 0.5;
            if (u > 0.0 && u < 1.0)
            {
                float w = pow(max(0.0, sin(PF_PI * pow(u, 0.8))), 0.9) * 0.42;
                float ai = aa((w - abs(q.x)) * sz, pm);
                if (ai > 0.02)
                {
                    a = max(a, ai);
                    tone = (0.84 + 0.26 * h11(fi * 4.7 + rnd * 11.0)) * (1.0 - 0.2 * (1.0 - smoothstep(-0.6, 0.15, c.y)));
                    if (abs(q.x) < 0.03 && u > 0.08) tone *= 1.1;
                    mixC = 0.45 * h11(fi * 6.1 + rnd * 5.0);
                    nl = normalize(float3(c * 1.2 + float2(q.x * 0.3, 0.0), 1.0));
                }
            }
        }
        return a;
    }
    // дальний цветок: звезда лепестков + серединка
    float nP = max(3.0, floor(sh.w)), wd = frac(sh.w) * 1.5;
    float rP = length(p), thP = atan2(p.y, p.x), cr = sh2.w > 0.0 ? sh2.w : 0.24;
    if (rP < cr) { mixC = 1.0; nl = normalize(float3(p / cr * 0.6, 1.0)); return 1.0; }
    float sect = abs(frac(thP / (2.0 * PF_PI) * nP + rnd) - 0.5) * 2.0;
    float pwS = wd * sin(PF_PI * min(1.0, pow(rP, 0.85))) * 1.2;
    nl = normalize(float3(p * 0.35, 1.0));
    tone = 0.9 + 0.1 * rP;
    return aa(pwS - sect, pm * nP / (PF_PI * max(rP, 0.05))) * aa(1.0 - rP, pm);
}

// ---------- ветер (глобальные параметры задаёт PlantForgeWind) ----------
float3 PFWindOffset(float3 p, float3 n, float3 f)
{
    float strength = _PFWind.z * _WindScale;
    if (strength <= 0.0) return p;
    float2 wd = _PFWind.xy;
    if (dot(wd, wd) < 1e-6) wd = float2(0.92, 0.38);
    wd = normalize(wd);
    float tm = _Time.y * (0.6 + _PFWind.w);
    float ph = p.x * 0.8 + p.z * 0.6;
    float b = f.x * f.x * strength;
    float s = sin(tm * 0.9 + ph) * 0.65 + sin(tm * 1.73 + ph * 1.7) * 0.35;
    float3 off = float3(wd.x, 0.0, wd.y) * b * s * 0.035;
    off.y -= abs(b * s) * 0.006;
    off += n * f.y * strength * 0.012 * sin(tm * 3.3 + ph * 5.0 + p.y * 7.0);
    return p + off;
}

float PFObjectScale() { return length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20)); }

// Вершина растения: ветер и развороты карточек/лент к точке зрения V (к камере, в тенях — к свету).
// Возвращает позицию в мире; R, U, Vout — базис карточки; C — центр карточки (для тени).
float3 PFVertexWorld(PFAttributes v, float3 viewPos, float3 viewDir, bool useDir, out float3 N, out float3 R, out float3 U, out float3 Vout, out float3 C, out bool facing)
{
    float sc = PFObjectScale();
    float3 P = TransformObjectToWorld(v.positionOS.xyz);
    float kind = v.uv0.z;
    bool axisKind = kind > 1.5 && kind < 3.5;
    float3 axisWS = normalize(TransformObjectToWorldDir(v.normalOS));
    float3 nWS = axisKind ? axisWS : TransformObjectToWorldNormal(v.normalOS);
    P = PFWindOffset(P, nWS, v.flex);
    C = P;
    float3 V = useDir ? viewDir : normalize(viewPos - P);
    N = nWS; R = float3(1, 0, 0); U = float3(0, 1, 0); facing = false;
    if (kind > 1.5 && kind < 2.5)                       // карточка к камере
    {
        facing = true;
        float hH = v.sh.z * sc;
        if (v.sh.y >= 32.0)                              // диск: к камере, но сплющен, как наклонённый круг
        {
            float3 A = axisWS;
            float c = dot(A, V);
            float3 Up = A - c * V;
            float l = length(Up);
            U = l < 1e-4 ? float3(0, 1, 0) : Up / l;
            R = normalize(cross(U, V));
            hH = v.sh.z * sc * max(abs(c), 0.32);
        }
        else if (v.sh.y >= 16.0)                         // осевая: крутится только вокруг своей оси
        {
            float3 A = axisWS;
            R = cross(A, V);
            float l = length(R);
            R = l < 1e-4 ? (abs(V.y) < 0.99 ? normalize(cross(float3(0, 1, 0), V)) : float3(1, 0, 0)) : R / l;
            U = cross(V, R);
            hH = v.sh.z * sc * max(l, min(1.0, v.sh.x / max(v.sh.z, 1e-6)));
        }
        else
        {
            R = cross(float3(0, 1, 0), V);
            R = length(R) < 1e-3 ? float3(1, 0, 0) : normalize(R);
            U = cross(V, R);
        }
        P += R * v.uv0.x * v.sh.x * sc + U * v.uv0.y * hH;
        N = V;
    }
    else if (kind > 2.5 && kind < 3.5)                  // лента к камере
    {
        facing = true;
        float3 T = axisWS; R = cross(T, V);
        R = length(R) < 1e-4 ? normalize(cross(T, float3(0, 1, 0)) + 1e-4) : normalize(R);
        P += R * v.uv0.y * v.sh.x * sc; U = T; N = V;
    }
    Vout = V;
    return P;
}

// ---------- поверхность: цвет, нормаль, прозрачность ----------
struct PFSurface { float3 albedo; float3 normalWS; float alpha; float trans; float gloss; float sharp; float soft; float sheen; };

PFSurface PFEvalSurface(PFVaryings i, bool front)
{
    PFSurface o;
    float kind = i.kindRnd.x, rnd = i.kindRnd.y;
    float3 N = normalize(i.normalWS), col = i.color;
    float alpha = 1.0, trans = 0.29, gloss = 0.0;
    float2 T = i.uv;
    float4 vSh = i.sh, vSh2 = i.sh2;
    if (kind > 0.5 && kind < 1.5)                        // пластина: лист, лепесток, чашелистик
    {
        float style = floor(vSh2.y * 0.5) * 2.0, wr = vSh2.y - style;   // 0 лист, 2 лепесток, 6 веточка-карточка
        float sTone = 1.0, sMid = 0.0;
        bool v2 = vSh2.x < 0.0;                          // лист 0.7: контур из лопастей, вырезы, отверстия, рельеф
        float vein = 0.0, av = 0.0; float4 rel = 0.0;
        float veinS = frac(vSh2.w), roundS = floor(vSh2.w) * 0.1;
        float u = T.x, s = 1.0;
        if (v2) pfLeafEval(T, vSh, vSh2, i.sh3, rnd, veinS, alpha, vein, rel, av);
        else
        {
            alpha = style > 5.0 ? sprayAlpha(T, vSh, vSh2, rnd, fwidth(T), sTone, sMid) : bladeAlpha(T, vSh, vSh2);
            s = style > 5.0 ? 1.0 : bladeOutline(u, vSh, vSh2);
            av = abs(T.y) / max(s, 0.05);
        }
        float petal = style > 1.0 && style < 3.0 ? 1.0 : 0.0;
        if (v2) { }
        else if (style > 5.0) { col *= sTone; vein = sMid * 0.7; av = 0.3; veinS = max(veinS, 0.5); }
        else if (veinS > 0.0)
        {
            if (petal < 0.5)                             // лист: центральная и боковые жилки
            {
                float midV = 1.0 - smoothstep(0.015, 0.07, av);
                float ph = u * 7.0 - av * 1.8 + rnd * 3.0;
                float dl = abs(frac(ph + 0.5) - 0.5);
                float lat = (1.0 - smoothstep(0.02, 0.05 + fwidth(ph), dl)) * smoothstep(0.08, 0.25, u) * (1.0 - smoothstep(0.5, 0.92, av));
                vein = max(midV * smoothstep(0.0, 0.04, u) * (1.0 - smoothstep(0.85, 1.0, u)), lat * 0.6);
            }
            else                                         // лепесток: тонкие прожилки от основания
            {
                float dl = abs(frac(av * 6.0 + 0.5) - 0.5);
                vein = (1.0 - smoothstep(0.06, 0.16 + fwidth(av) * 6.0, dl)) * (1.0 - smoothstep(0.1, 0.65, u)) * 0.55;
            }
        }
        col = lerp(col, col * 1.24 + float3(0.025, 0.03, 0.0), v2 ? vein : vein * veinS);
        col *= 1.0 - 0.12 * smoothstep(0.6, 1.0, av);
        if (v2 && (rel.x != 0.0 || rel.y != 0.0))       // рельеф между жилками: градиент высоты по поверхности (лицевой стороны)
        {
            float3 dpdx = ddx(i.positionWS), dpdy = ddy(i.positionWS);
            float3 r1 = cross(dpdy, N), r2 = cross(N, dpdx);
            float det = dot(dpdx, r1);
            float3 tU = r1 * ddx(T.x) + r2 * ddy(T.x);
            float2 dF = float2(ddx(rel.z), ddy(rel.z)), dY = float2(ddx(rel.w), ddy(rel.w));
            dF *= step(abs(dF), 0.5); dY *= step(abs(dY), 0.05);          // на стыке лопастей координаты скачут — там без рельефа
            float hx = rel.x * dF.x + rel.y * dY.x, hy = rel.x * dF.y + rel.y * dY.y;
            float3 g = (r1 * hx + r2 * hy) * (det < 0.0 ? -1.0 : 1.0) * rsqrt(max(dot(tU, tU), 1e-30));
            N = normalize(N - g);
        }
        if (!front) { N = -N; col = col * 1.15 + 0.015; }
        if (roundS > 0.0 && style < 3.0)                 // объём светом: пластина «скатывается» от жилки к краям
        {
            float3 Tu, Tv; uvFrame(i.positionWS, T, N, Tu, Tv);
            float x = v2 ? clamp(sign(T.y) * av, -1.0, 1.0) : clamp(T.y / max(s, 0.05), -1.0, 1.0);
            N = normalize(N + Tv * x * (0.35 + 0.65 * x * x) * roundS * 1.1);
            col *= 1.0 - 0.08 * roundS * x * x;
        }
        if (wr > 0.0)                                    // мелкая рябь — только нормалью
        {
            float3 Tu, Tv; uvFrame(i.positionWS, T, N, Tu, Tv);
            float ph = u * 21.0 + T.y * 6.0 + rnd * 6.2832;
            float k = wr * (0.3 + 0.7 * av) * 0.55;
            N = normalize(N + (Tu * cos(ph) + Tv * sin(ph * 0.73 + T.y * 3.0)) * k);
            col *= 1.0 - 0.07 * wr * sin(ph);
        }
        trans = 0.42;
    }
    else if ((kind > 1.5 && kind < 2.5) || kind > 3.5)   // карточки
    {
        float3 nl; float mixC2, tone;
        alpha = spriteAlpha(vSh.y, T, fwidth(T), vSh, vSh2, rnd, nl, mixC2, tone);
        if (kind > 3.5)
        {
            float3 Tt = normalize(cross(N, abs(N.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0)));
            N = normalize(N * nl.z + Tt * nl.x * 0.35 + cross(N, Tt) * nl.y * 0.35);
            if (!front) N = -N;
        }
        else N = normalize(i.R * nl.x + i.U * nl.y + i.V * nl.z);
        if (mixC2 < -0.5) col = lerp(col, float3(1.0, 0.97, 0.92), 0.5);
        else col = lerp(col, vSh2.xyz, saturate(mixC2)) * tone;
        gloss = pfmod(vSh.y, 16.0) < 0.5 ? vSh2.w : 0.0;
        trans = 0.35;
    }
    else if (kind > 2.5 && kind < 3.5)                   // лента
    {
        float v = clamp(T.y, -1.0, 1.0);
        N = normalize(i.R * v + i.V * sqrt(max(0.0, 1.0 - v * v)));
    }
    else                                                 // обычная поверхность
    {
        if (!front) N = -N;
        float u = T.x, v = T.y;
        if (vSh.x < -1.5)                                // трубка цветка: чешуйки черепицей
        {
            float ru = u * 7.0, ri = floor(ru);
            float a = v * 9.0 + 0.5 * pfmod(ri, 2.0);
            float2 q = float2(frac(a) - 0.5, frac(ru));
            float w = 0.52 * (1.0 - q.y * q.y);
            float edge = smoothstep(w - 0.12, w, abs(q.x));
            float fade = 1.0 - smoothstep(0.3, 0.9, max(fwidth(a), fwidth(ru)));
            float3 Tu, Tv; uvFrame(i.positionWS, T, N, Tu, Tv);
            N = normalize(N + (Tu * (0.55 - q.y) * 0.6 + Tv * q.x * 0.5) * fade);
            col *= lerp(1.0, (0.9 + 0.18 * q.y) * (1.0 - 0.16 * edge), fade);
        }
        else if (vSh.x < -0.5)                           // серединка цветка: цветочки бугорками по кольцам
        {
            float ru = (1.0 - u) * 9.0, ri = floor(ru);
            float a = v * max(5.0, floor(5.7 * (ri + 0.5))) + 0.5 * pfmod(ri, 2.0);
            float2 q = float2(frac(a) - 0.5, frac(ru) - 0.5);
            float bump = 1.0 - smoothstep(0.12, 0.5, length(q));
            float fade = 1.0 - smoothstep(0.3, 0.9, max(fwidth(a), fwidth(ru)));
            float3 Tu, Tv; uvFrame(i.positionWS, T, N, Tu, Tv);
            N = normalize(N + (Tv * q.x - Tu * q.y) * bump * 0.9 * fade);
            col *= lerp(1.0, 0.78 + 0.34 * bump, fade);
        }
        if (vSh.x > 0.0)                                 // кора: мягкие пятна и тёмные чёрточки
        {
            float cu = u * 24.0, cv = v * max(4.0, vSh.y * 0.6) + 0.5 * pfmod(floor(cu), 2.0);
            float2 id = floor(float2(cu, cv)), f = frac(float2(cu, cv)) - 0.5;
            float hs = h11(id.x * 7.13 + id.y * 3.71 + rnd * 11.0);
            float len = 0.18 + 0.28 * hs;
            float dash = (1.0 - smoothstep(0.07, 0.13, abs(f.x))) * (1.0 - smoothstep(len - 0.06, len, abs(f.y))) * step(0.4, hs);
            dash *= 1.0 - smoothstep(0.25, 0.7, max(fwidth(cu), fwidth(cv)));
            float blot = 0.5 + 0.5 * sin(u * 6.0 + sin(v * 12.566 + rnd * 5.0) * 1.5) * sin(v * 18.85 + u * 2.5);
            col *= 1.0 - vSh.x * (0.6 * dash + 0.14 * blot);
        }
        if (vSh2.x > 0.5)                                // рёбра кактуса
        {
            float th = v * 2.0 * PF_PI;
            float2 rs = ribS(th, vSh2.x, abs(vSh.w), vSh2.y);
            float rf = 1.0 - smoothstep(0.2, 0.55, fwidth(v * vSh2.x));   // у макушки рёбра мельче пикселя — гасим (иначе муар)
            if (vSh.w > 0.0)                             // вдали рёбер в геометрии нет — нормали по профилю
            {
                float3 Tu, Tv; uvFrame(i.positionWS, T, N, Tu, Tv);
                N = normalize(N * lerp(1.0, rs.x, rf) - Tv * rs.y * rf);
            }
            col *= 1.0 - (1.0 - rs.x) * 1.5 * rf;
            if (vSh2.w > 0.0 && vSh.x <= 0.0 && rf > 0.0)   // ареолы вместо колючек вдали
            {
                float a = (th - vSh2.y) * vSh2.x / (2.0 * PF_PI);
                float ri = floor(a + 0.5), da = a - ri;
                ri = pfmod(ri, vSh2.x);
                float b = frac((u - vSh.y) / vSh2.z - 0.5 * pfmod(ri, 2.0) + 0.5) - 0.5;
                float d = length(float2(da * 0.7, b));
                col = lerp(col, float3(0.86, 0.82, 0.74), (1.0 - smoothstep(vSh2.w * 0.3, vSh2.w + fwidth(d), d)) * 0.8 * rf);
            }
        }
        gloss = vSh.z;
    }
    // поверхность органа из конструктора (у старых мешей — как раньше); «классический свет» её не читает
    float4 sf = PFSurfDecode(i.part.y);
    float sharp = 0.5, soft = 0.0, sheen = 0.0;
    if (sf.x >= 0.0 && _PFClassic < 0.5)
    {
        gloss = max(gloss, sf.x);
        sharp = sf.y; sheen = sf.z; soft = sf.w;
        trans *= 1.0 + soft;
    }
    o.albedo = col * _Tint.rgb;
    o.normalWS = N;
    o.alpha = alpha;
    o.trans = trans;
    o.gloss = gloss;
    o.sharp = sharp;
    o.soft = soft;
    o.sheen = sheen;
    return o;
}

// только прозрачность (для теней и глубины)
float PFEvalAlpha(PFVaryings i)
{
    float kind = i.kindRnd.x;
    if (kind > 0.5 && kind < 1.5)
    {
        float t, m;
        if (i.sh2.x < 0.0) return bladeAlphaV2(i.uv, i.sh, i.sh2, i.sh3, i.kindRnd.y);
        return i.sh2.y > 5.9 ? sprayAlpha(i.uv, i.sh, i.sh2, i.kindRnd.y, fwidth(i.uv), t, m) : bladeAlpha(i.uv, i.sh, i.sh2);
    }
    if ((kind > 1.5 && kind < 2.5) || kind > 3.5)
    {
        float3 nl; float m, t;
        return spriteAlpha(i.sh.y, i.uv, fwidth(i.uv), i.sh, i.sh2, i.kindRnd.y, nl, m, t);
    }
    return 1.0;
}

// глубина точки для SV_Depth (импостеры пишут глубину сами)
float PFDeviceDepth(float4 cs)
{
    float z = cs.z / cs.w;
    #if UNITY_REVERSED_Z
        return z;
    #else
        return z * 0.5 + 0.5;
    #endif
}

#endif
