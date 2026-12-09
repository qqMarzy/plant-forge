// ============================================================================
//  Plant Forge · сборщик меша и геометрические примитивы (перенос mesh.js)
//
//  Мелкую форму рисует шейдер, а не полигоны. У каждой вершины кроме
//  позиции, нормали и цвета есть:
//    UV0 (4) — x, y: координаты на поверхности, z: вид поверхности (Kind), w: случайное число органа
//    UV1 (3) — flex: x — рычаг изгиба на ветру, y — трепет, z — номер части
//    UV2 (4) — параметры формы для шейдера (зависят от вида поверхности)
//    UV3 (4) — ещё параметры / второй цвет
//  Индексы — два сабмеша: обычная геометрия и плоды-импостеры (им нужен
//  шейдер, который пишет глубину).
// ============================================================================
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PlantForge
{
    /// <summary>Виды поверхностей (UV0.z).</summary>
    public static class Kind
    {
        public const int SOLID = 0;     // стебли, плоды, цветоложе; кора, рёбра и ареолы — в шейдере
        public const int BLADE = 1;     // лист / лепесток / чашелистик: контур, зубчики, жилки — в шейдере
        public const int SPRITE = 2;    // карточка к камере: ягоды, колоски, облака листвы, дальние цветки
        public const int RIBBON = 3;    // тонкий стебель лентой к камере
        public const int CARD = 4;      // неподвижная карточка с рисунком
        public const int IMPOSTOR = 5;  // плод-эллипсоид: шейдер пересекает луч с эллипсоидом и пишет глубину
    }
    /// <summary>Рисунки карточек (UV2.y) и прибавки к ним.</summary>
    public static class Spr
    {
        public const int BERRY = 0, GRAIN = 1, STAR = 2, NEEDLE = 3, FOLIAGE = 4, FLOWER = 5;
        public const int AXIAL = 16;    // карточка вращается только вокруг своей оси
        public const int DISK = 32;     // диск к камере, сплющенный по наклону своей оси
    }

    /// <summary>Вершина растения: ровно то, что уходит в вершинный буфер Unity (116 байт).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PlantVertex
    {
        public float px, py, pz;        // Position
        public float nx, ny, nz;        // Normal
        public float r, g, b, a;        // Color (линейный)
        public float u, v, kind, rnd;   // TexCoord0
        public float fb, ff, part;      // TexCoord1 (flex)
        public float s0, s1, s2, s3;    // TexCoord2
        public float t0, t1, t2, t3;    // TexCoord3
        public float w0, w1, w2, w3;    // TexCoord7 — форма листа 0.7 (упакованные лопасти, вырезы, отверстия)
    }

    public sealed class MeshBuilder
    {
        static readonly double[] Z4 = { 0, 0, 0, 0 };
        public PlantVertex[] verts = new PlantVertex[4096];
        public int vc;
        public readonly List<int> indices = new List<int>(8192), indicesImp = new List<int>(512);
        public int part, kind;
        public double rnd;
        public double[] sh = Z4, sh2 = Z4, sh3 = Z4;
        public V3 min, max;
        public int lod;
        public double pxm, size;
        // поверхность текущего органа: код для шейдера (альфа цвета вершины), множители разброса цвета, тень в кроне
        public float surf = 1f;
        public double cmR = 1, cmG = 1, cmB = 1, shadeK, shadeS = 1;

        public MeshBuilder() { Clear(); }
        public void Clear()
        {
            vc = 0; indices.Clear(); indicesImp.Clear();
            part = 0; Mat(Kind.SOLID);
            NoSurface();
            ResetBounds();
        }
        /// <summary>Поверхность «как раньше»: шейдер берёт блеск из своих каналов, без разброса цвета и тени в кроне.</summary>
        public void NoSurface() { surf = 1f; cmR = cmG = cmB = 1; shadeK = 0; }

        /// <summary>Код поверхности для шейдера: −(1 + блеск + 64·чёткость + 4096·бархат + 262144·мягкость), каждое 0…63.
        /// Отрицательный — признак новых данных (у старых мешей альфа = 1).</summary>
        public static float SurfCode(double gloss, double sharp, double sheen, double soft)
        {
            int Q(double x) => (int)Math.Round(Math.Max(0, Math.Min(1, x)) * 63);
            return -(1f + Q(gloss) + 64f * Q(sharp) + 4096f * Q(sheen) + 262144f * Q(soft));
        }

        /// <summary>Цвет с разбросом органа и тенью в кроне (по положению и нормали вершины).</summary>
        public V3 Tone(V3 c, V3 p, V3 n)
        {
            double k = 1;
            if (shadeK > 0)
            {
                double s = Math.Max(0.05, shadeS);
                double radial = M.Smooth(Math.Sqrt(p.x * p.x + p.z * p.z) / (s * 0.38));
                double high = M.Smooth((p.y / s - 0.35) / 0.6);
                double up = n.y * 0.5 + 0.5;
                k = 1 - shadeK * 0.6 * (1 - M.Clamp01(0.42 * radial + 0.28 * high + 0.3 * up));
            }
            return new V3(c.x * cmR * k, c.y * cmG * k, c.z * cmB * k);
        }
        public void ResetBounds()
        {
            min = new V3(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
            max = new V3(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        }
        public int Tris => (indices.Count + indicesImp.Count) / 3;
        public bool HasBounds => !double.IsInfinity(min.x);
        /// <summary>Материал для следующих вершин.</summary>
        public void Mat(int kind, double rnd = 0, double[] sh = null, double[] sh2 = null, double[] sh3 = null)
        {
            this.kind = kind; this.rnd = rnd; this.sh = sh ?? Z4; this.sh2 = sh2 ?? Z4; this.sh3 = sh3 ?? Z4;
        }
        public int V(V3 p, V3 n, V3 c, double fb, double ff, double u, double w)
        {
            if (vc == verts.Length) Array.Resize(ref verts, verts.Length * 2);
            ref var q = ref verts[vc];
            q.px = (float)p.x; q.py = (float)p.y; q.pz = (float)p.z;
            q.nx = (float)n.x; q.ny = (float)n.y; q.nz = (float)n.z;
            if (cmR != 1 || cmG != 1 || cmB != 1 || shadeK > 0) c = Tone(c, p, n);
            q.r = (float)c.x; q.g = (float)c.y; q.b = (float)c.z; q.a = surf;
            q.u = (float)u; q.v = (float)w; q.kind = kind; q.rnd = (float)rnd;
            q.fb = (float)fb; q.ff = (float)ff; q.part = part;
            q.s0 = (float)sh[0]; q.s1 = (float)sh[1]; q.s2 = (float)sh[2]; q.s3 = (float)sh[3];
            q.t0 = (float)sh2[0]; q.t1 = (float)sh2[1]; q.t2 = (float)sh2[2]; q.t3 = (float)sh2[3];
            q.w0 = (float)sh3[0]; q.w1 = (float)sh3[1]; q.w2 = (float)sh3[2]; q.w3 = (float)sh3[3];
            if (p.x < min.x) min.x = p.x; if (p.x > max.x) max.x = p.x;
            if (p.y < min.y) min.y = p.y; if (p.y > max.y) max.y = p.y;
            if (p.z < min.z) min.z = p.z; if (p.z > max.z) max.z = p.z;
            return vc++;
        }
        public void Grow(V3 p, double r)
        {
            min.x = Math.Min(min.x, p.x - r); max.x = Math.Max(max.x, p.x + r);
            min.y = Math.Min(min.y, p.y - r); max.y = Math.Max(max.y, p.y + r);
            min.z = Math.Min(min.z, p.z - r); max.z = Math.Max(max.z, p.z + r);
        }
        public void Tri(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }
    }

    /// <summary>Кривая трубки: центры, касательные, рамка, радиусы, цвета, ветер, длина дуги.</summary>
    public sealed class TubeData
    {
        public List<V3> cs, ts, ns, bs, cols;
        public List<double> rads, fx, arcs;
    }

    public delegate V3 ColorFn(double u, double v, bool under);
    public delegate void FxFn(double u, out double fb, out double ff);

    public sealed class BladeOpts
    {
        public int rows = 1, cols = 2;
        public double len, wid, bend, bendPow = 1.5, lateral, twist, asym, fold, cup, curl, wave, waveFreq, wavePhase, rnd;
        public double floor = double.NegativeInfinity;   // ниже — не опускается (лист ложится на землю)
        public bool full;
        public FxFn fx;
        public ColorFn color;
        public double[] sh = { 0, 0, 0, 0 }, sh2 = { 0, 0, 0, 0 }, sh3;
        // лист 0.7: форма для охвата (null — старая формула), начало пластины позади черешка (u0 ≤ 0, ушки),
        // ширина формы в долях длины (asp) — v вершин в долях wid, как и раньше
        public double u0;
        public Func<double, double, double> cover;   // охват пластины на участке [ua, ub] в долях длины (null — старая формула)
        public double asp = 1;                         // полуширина формы в долях длины: v = y / asp
    }

    public sealed class BladeResult { public V3[] mids, tans, sides, Ns; public double[] us; public int zero; }

    public sealed class LensOpts
    {
        public int rows, segs;
        public double len, wid, thick, A, Bx, heart, bend, bendPow = 1.5, twist, fold, keel, channel, sharp, gloss, rnd;
        public double floor = double.NegativeInfinity;
        public FxFn fx;
        public ColorFn color;
    }

    public static class Emit
    {
        /// <summary>Сечение с рёбрами (кактус): (радиус-множитель, его производная по углу).</summary>
        public static void RibShape(double th, int ribs, double depth, double phase, out double s, out double ds)
        {
            if (ribs == 0 || depth <= 0) { s = 1; ds = 0; return; }
            double a = ribs * (th - phase);
            double f = Math.Max(1e-3, 0.5 + 0.5 * Math.Cos(a));
            s = 1 - depth * (1 - Math.Pow(f, 0.7));
            ds = depth * 0.7 * Math.Pow(f, -0.3) * (-0.5 * ribs * Math.Sin(a));
        }
        public static double RibS(double th, int ribs, double depth, double phase) { RibShape(th, ribs, depth, phase, out double s, out _); return s; }

        // ---------- трубка: стебли, ветки, ствол, тело кактуса ----------
        public static void Tube(MeshBuilder B, TubeData T, int segs, int ribs, double ribDepth, double ribPhase, double capH, int capRings)
        {
            var cs = T.cs; var ts = T.ts; var ns = T.ns; var bs = T.bs; var rads = T.rads; var cols = T.cols; var fx = T.fx; var arcs = T.arcs;
            int K = cs.Count, bse = B.vc, row = segs + 1;
            var cosA = new double[segs + 1]; var sinA = new double[segs + 1]; var shp = new double[segs + 1]; var dsh = new double[segs + 1];
            for (int s = 0; s <= segs; s++)
            {
                double a = (double)s / segs * M.TAU;
                cosA[s] = Math.Cos(a); sinA[s] = Math.Sin(a);
                RibShape(a, ribs, ribDepth, ribPhase, out shp[s], out dsh[s]);
            }
            void Ring(V3 c, V3 n, V3 b, double r, V3 col, double f, double u, bool hasNT, V3 nT, double nScale)
            {
                for (int s = 0; s <= segs; s++)
                {
                    double ca = cosA[s], sa = sinA[s];
                    var er = new V3(n.x * ca + b.x * sa, n.y * ca + b.y * sa, n.z * ca + b.z * sa);
                    var et = new V3(-n.x * sa + b.x * ca, -n.y * sa + b.y * ca, -n.z * sa + b.z * ca);
                    var nr = M.Norm(new V3(er.x * shp[s] - et.x * dsh[s], er.y * shp[s] - et.y * dsh[s], er.z * shp[s] - et.z * dsh[s]), er);
                    if (hasNT) nr = M.Norm(nr * nScale + nT);
                    B.V(M.Madd(c, er, r * shp[s]), nr, col, f, 0, u, (double)s / segs);
                }
            }
            for (int j = 0; j < K; j++) Ring(cs[j], ns[j], bs[j], rads[j], cols[j], fx[j], arcs != null ? arcs[j] : j, false, V3.Zero, 1);
            for (int j = 0; j < K - 1; j++)
                for (int s = 0; s < segs; s++)
                {
                    int a0 = bse + j * row + s;
                    B.Tri(a0, a0 + row, a0 + 1); B.Tri(a0 + 1, a0 + row, a0 + row + 1);
                }
            if (capH > 0 && capRings > 0)
            {
                int L = K - 1;
                double r = rads[L], u0 = arcs != null ? arcs[L] : L;
                V3 t = ts[L];
                int prev = bse + L * row;
                for (int k = 1; k < capRings; k++)
                {
                    double ph = (double)k / capRings * Math.PI / 2, cp = Math.Cos(ph), sp = Math.Sin(ph);
                    int start = B.vc;
                    double nx = cp / Math.Max(r, 1e-6), ny = sp / Math.Max(capH, 1e-6), nl = M.Hypot(nx, ny);
                    Ring(M.Madd(cs[L], t, capH * sp), ns[L], bs[L], r * cp, cols[L], fx[L], u0 + capH * sp, true, t * (ny / nl), nx / nl);
                    for (int s = 0; s < segs; s++) { B.Tri(prev + s, start + s, prev + s + 1); B.Tri(prev + s + 1, start + s, start + s + 1); }
                    prev = start;
                }
                int apex = B.V(M.Madd(cs[L], t, capH), t, cols[L], fx[L], 0, u0 + capH, 0.5);
                for (int s = 0; s < segs; s++) B.Tri(prev + s, apex, prev + s + 1);
            }
        }

        // ---------- контур пластины: тот же расчёт, что в шейдере ----------
        public static double BladeOutline(double u, double A, double Bx, double teeth, double lobes, double heart)
        {
            if (u < 0 || u > 1) return 0;
            double s = Math.Pow(Math.Max(0, Math.Sin(Math.PI * Math.Pow(Math.Max(u, 1e-4), A))), Bx);
            if (heart > 0) s = Math.Max(s, heart * Math.Sqrt(Math.Max(0, Math.Sin(Math.PI * Math.Min(1, (u + 0.03) / 0.55)))) * (1 - M.SmoothStep(0.2, 0.6, u)));
            double tN = Math.Floor(teeth), tD = teeth - tN;
            if (tN > 0 && tD > 0) s *= 1 - tD * 0.6 * Math.Pow(1 - M.Frac(u * tN), 1.5) * M.SmoothStep(0, 0.12, u) * M.SmoothStep(1, 0.9, u);
            double lN = Math.Floor(lobes), lD = lobes - lN;
            if (lN > 0 && lD > 0) s *= 1 - lD * (0.5 + 0.5 * Math.Cos(M.TAU * u * lN)) * M.SmoothStep(1, 0.82, u);
            return s;
        }

        // ---------- пластина: лист, лепесток, чашелистик ----------
        public static BladeResult BladeStrip(MeshBuilder B, V3 bse, V3 dir0, V3 side0, BladeOpts o)
        {
            int cols = o.cols;
            double u0 = Math.Min(0, o.u0);
            // ряды: позади черешка (ушки) — nb рядов до u = 0, дальше nu рядов до кончика
            int nuF = Math.Max(1, o.rows), nb = u0 < 0 ? Math.Max(1, (int)Math.Ceiling(nuF * -u0 * 0.85)) : 0;   // ушки за черешком: реже — они почти плоские
            int nu = nb + nuF;
            var us = new double[nu + 1];
            for (int k = 0; k <= nu; k++) us[k] = k < nb ? u0 * (1 - (double)k / nb) : (double)(k - nb) / nuF;
            var mids = new V3[nu + 1]; var tans = new V3[nu + 1]; var sides = new V3[nu + 1];
            double bp = o.bendPow != 0 ? o.bendPow : 1.5;
            for (int k = 0; k < nb; k++) { mids[k] = M.Madd(bse, dir0, us[k] * o.len); tans[k] = dir0; sides[k] = side0; }
            {
                V3 p = bse, d = dir0, sd = side0;
                double step = o.len / nuF, den = Math.Pow(nuF, bp);
                for (int k = 0; k <= nuF; k++)
                {
                    mids[nb + k] = p; tans[nb + k] = d; sides[nb + k] = sd;
                    if (k < nuF)
                    {
                        d = M.Rot(d, sd, o.bend * (Math.Pow(k + 1, bp) - Math.Pow(k, bp)) / den);
                        if (o.lateral != 0) { V3 N = M.Norm(M.Cross(d, sd)); double a = o.lateral / nuF; d = M.Rot(d, N, a); sd = M.Rot(sd, N, a); }
                        if (o.twist != 0) sd = M.Rot(sd, d, o.twist / nuF);
                        sd = M.Norm(sd - d * M.Dot(sd, d), M.Perp(d));
                        p = M.Madd(p, d, step);
                    }
                }
            }
            // ширина ленты в каждом ряду — максимум контура между соседними рядами (с запасом)
            var cover = new double[nu + 1];
            for (int k = 0; k <= nu; k++)
            {
                if (o.cover != null)
                {
                    cover[k] = o.cover(k > 0 ? us[k - 1] : us[k], k < nu ? us[k + 1] : us[k]) / Math.Max(o.asp, 1e-4);
                    continue;
                }
                double mm = 0;
                for (int j = 0; j <= 8; j++)
                {
                    double uu = us[k] + (j / 4.0 - 1) / nuF;
                    if (uu >= 0 && uu <= 1) mm = Math.Max(mm, BladeOutline(uu, o.sh[0], o.sh[1], o.sh[2], o.sh[3], o.sh2[2] < 0 ? 0 : o.sh2[2]));
                }
                cover[k] = o.full ? 1.02 : Math.Min(1.25, mm * 1.04 + 0.015);
            }
            double[] vs;
            if (cols == 2) vs = new double[] { -1, 1 };
            else { int cc = cols % 2 == 1 ? cols : cols + 1; vs = new double[cc]; for (int j = 0; j < cc; j++) vs[j] = -1 + 2.0 * j / (cc - 1); }
            int C = vs.Length;
            double asym = o.asym, wid = o.wid;
            var G = new V3[(nu + 1) * C]; var Ns = new V3[nu + 1];
            for (int k = 0; k <= nu; k++)
            {
                V3 N = M.Norm(M.Cross(tans[k], sides[k]));
                Ns[k] = N;
                for (int j = 0; j < C; j++)
                {
                    double v = vs[j] * cover[k], av = Math.Abs(v), ad = Math.Min(av, 1.25), uw = M.Clamp01(us[k]);
                    double w = v * wid * (v < 0 ? 1 - asym : 1 + asym);
                    double h = wid * (o.fold * ad + o.cup * ad * ad - o.curl * Math.Max(0, ad - 0.45) * 1.8
                        + o.wave * ad * ad * Math.Sin(uw * o.waveFreq + v * 2 + o.wavePhase));
                    V3 q = M.Madd(M.Madd(mids[k], sides[k], w), N, h);
                    if (q.y < o.floor) q = new V3(q.x, o.floor, q.z);
                    G[k * C + j] = q;
                }
            }
            B.Mat(Kind.BLADE, o.rnd, o.sh, o.sh2, o.sh3);
            int b0 = B.vc;
            for (int k = 0; k <= nu; k++)
            {
                double fb = 0, ff = 0;
                o.fx?.Invoke(Math.Max(0, us[k]), out fb, out ff);
                for (int j = 0; j < C; j++)
                {
                    V3 du = G[Math.Min(k + 1, nu) * C + j] - G[Math.Max(k - 1, 0) * C + j];
                    V3 dv = G[k * C + Math.Min(j + 1, C - 1)] - G[k * C + Math.Max(j - 1, 0)];
                    V3 n = M.Cross(du, dv);
                    double l = M.Len(n);
                    n = l > 1e-12 ? n * (1 / l) : Ns[k];
                    double v = vs[j] * cover[k];
                    B.V(G[k * C + j], n, o.color(M.Clamp01(us[k]), v, false), fb, ff, us[k], v);
                }
            }
            for (int k = 0; k < nu; k++)
                for (int j = 0; j < C - 1; j++)
                {
                    int a = b0 + k * C + j;
                    B.Tri(a, a + C, a + 1); B.Tri(a + 1, a + C, a + C + 1);
                }
            return new BladeResult { mids = mids, tans = tans, sides = sides, Ns = Ns, us = us, zero = nb };
        }

        // ---------- замкнутая по кругу сетка: плоды, цветоложе, серединка ----------
        public static void Revolve(MeshBuilder B, V3[] G, int rows, int segs, V3[] centers, V3[] poleN, Func<int, int, V3> colorFn, double fb, double ff)
        {
            int bse = B.vc;
            for (int r = 0; r < rows; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    V3 p = G[r * segs + s];
                    V3 du = G[Math.Min(r + 1, rows - 1) * segs + s] - G[Math.Max(r - 1, 0) * segs + s];
                    V3 dv = G[r * segs + (s + 1) % segs] - G[r * segs + (s + segs - 1) % segs];
                    V3 n = M.Cross(du, dv);
                    double l = M.Len(n);
                    if (l < 1e-12 || M.Len(dv) < 1e-9) n = poleN[r];
                    else { n = n * (1 / l); if (M.Dot(n, p - centers[r]) < 0) n = -n; }
                    B.V(p, n, colorFn(r, s), fb, ff, (double)r / Math.Max(1, rows - 1), (double)s / segs);
                }
            }
            for (int r = 0; r < rows - 1; r++)
                for (int s = 0; s < segs; s++)
                {
                    int a0 = bse + r * segs + s, a1 = bse + r * segs + (s + 1) % segs;
                    B.Tri(a0, a1, a0 + segs); B.Tri(a1, a1 + segs, a0 + segs);
                }
        }
        public static void Lathe(MeshBuilder B, V3 origin, V3 A, V3 nR, V3 bR, double[][] prof, int segs, Func<double, V3> colorFn, double fb)
        {
            int rows = prof.Length;
            var G = new V3[rows * segs]; var centers = new V3[rows]; var poleN = new V3[rows];
            for (int r = 0; r < rows; r++)
            {
                V3 c = M.Madd(origin, A, prof[r][1]);
                centers[r] = c;
                poleN[r] = r == 0 ? A * (rows > 1 && prof[1][1] < prof[0][1] ? 1 : -1) : A * (prof[r][1] >= prof[r - 1][1] ? 1 : -1);
                for (int s = 0; s < segs; s++)
                {
                    double a = (double)s / segs * M.TAU, ca = Math.Cos(a), sa = Math.Sin(a);
                    G[r * segs + s] = M.Madd(c, new V3(nR.x * ca + bR.x * sa, nR.y * ca + bR.y * sa, nR.z * ca + bR.z * sa), prof[r][0]);
                }
            }
            Revolve(B, G, rows, segs, centers, poleN, (r, s) => colorFn((double)r / Math.Max(1, rows - 1)), fb, 0);
        }

        // ---------- карточка, повёрнутая к камере (2 треугольника) ----------
        public static void Sprite(MeshBuilder B, V3 center, V3? axis, double halfW, double halfH, V3 color, int type, double p1, V3 color2, double extra, double rnd, double fb, double ff)
        {
            B.Mat(Kind.SPRITE, rnd, new[] { halfW, type, halfH, p1 }, new[] { color2.x, color2.y, color2.z, extra });
            V3 n = axis ?? V3.Up;
            int i0 = B.vc;
            B.V(center, n, color, fb, ff, -1, -1); B.V(center, n, color, fb, ff, 1, -1);
            B.V(center, n, color, fb, ff, 1, 1); B.V(center, n, color, fb, ff, -1, 1);
            B.Tri(i0, i0 + 1, i0 + 2); B.Tri(i0, i0 + 2, i0 + 3);
            B.Grow(center, Math.Max(halfW, halfH));
        }
        // ---------- неподвижная карточка с рисунком ----------
        public static void Card(MeshBuilder B, V3 center, V3 normal, V3 xAxis, double halfW, double halfH, V3 color, int type, double p1, V3 color2, double extra, double rnd, double fb)
        {
            V3 yAxis = M.Norm(M.Cross(normal, xAxis));
            B.Mat(Kind.CARD, rnd, new[] { halfW, type, halfH, p1 }, new[] { color2.x, color2.y, color2.z, extra });
            int i0 = B.vc;
            int[] xs = { -1, 1, 1, -1 }, ys = { -1, -1, 1, 1 };
            for (int i = 0; i < 4; i++) B.V(center + (xAxis * (xs[i] * halfW) + yAxis * (ys[i] * halfH)), normal, color, fb, 0, xs[i], ys[i]);
            B.Tri(i0, i0 + 1, i0 + 2); B.Tri(i0, i0 + 2, i0 + 3);
        }
        // ---------- лента вдоль кривой, повёрнутая к камере ----------
        public static void Ribbon(MeshBuilder B, List<V3> cs, List<V3> ts, List<double> rads, List<V3> cols, List<double> fx, List<double> arcs, double rnd, int count = -1)
        {
            int n = count < 0 ? cs.Count : count;
            int i0 = B.vc;
            for (int j = 0; j < n; j++)
            {
                B.Mat(Kind.RIBBON, rnd, new[] { rads[j], 0, 0, 0 });
                B.V(cs[j], ts[j], cols[j], fx[j], 0, arcs[j], -1);
                B.V(cs[j], ts[j], cols[j], fx[j], 0, arcs[j], 1);
                B.Grow(cs[j], rads[j]);
            }
            for (int j = 0; j < n - 1; j++) { int a = i0 + j * 2; B.Tri(a, a + 2, a + 1); B.Tri(a + 1, a + 2, a + 3); }
        }
        // ---------- плод-импостер: эллипсоид на одной карточке ----------
        public static void Impostor(MeshBuilder B, V3 center, V3 axis, double R, double H, V3 col0, V3 col1, double lobes, double dent, double gloss, double rnd, double fb, double ff)
        {
            col1 = B.Tone(col1, center, axis);              // второй цвет — с тем же разбросом и тенью, что первый (его тонирует V)
            B.Mat(Kind.IMPOSTOR, rnd, new[] { R, H, lobes, M.JsRound(M.Clamp(gloss, 0, 1) * 20) + Math.Min(0.99, Math.Max(0, dent)) }, new[] { col1.x, col1.y, col1.z, 0 });
            int i0 = B.vc;
            B.V(center, axis, col0, fb, ff, -1, -1); B.V(center, axis, col0, fb, ff, 1, -1);
            B.V(center, axis, col0, fb, ff, 1, 1); B.V(center, axis, col0, fb, ff, -1, 1);
            B.indicesImp.Add(i0); B.indicesImp.Add(i0 + 1); B.indicesImp.Add(i0 + 2);
            B.indicesImp.Add(i0); B.indicesImp.Add(i0 + 2); B.indicesImp.Add(i0 + 3);
            B.Grow(center, Math.Max(R, H));
        }

        // ---------- мясистый лист: замкнутая «линза» без дыр ----------
        public static void Lens(MeshBuilder B, V3 bse, V3 dir0, V3 side0, LensOpts o)
        {
            int nu = Math.Max(3, o.rows), segs = Math.Max(4, o.segs) & ~1;
            const int NF = 24;
            var fm = new V3[NF + 1]; var ft = new V3[NF + 1]; var fs = new V3[NF + 1];
            V3 p = bse, d = dir0, sd = side0;
            double step = o.len / NF, bp = o.bendPow != 0 ? o.bendPow : 1.5, den = Math.Pow(NF, bp);
            for (int k = 0; k <= NF; k++)
            {
                fm[k] = p; ft[k] = d; fs[k] = sd;
                if (k < NF)
                {
                    d = M.Rot(d, sd, o.bend * (Math.Pow(k + 1, bp) - Math.Pow(k, bp)) / den);
                    if (o.twist != 0) sd = M.Rot(sd, d, o.twist / NF);
                    sd = M.Norm(sd - d * M.Dot(sd, d), M.Perp(d));
                    p = M.Madd(p, d, step);
                }
            }
            V3 Lv(V3 a, V3 b, double t) => a * (1 - t) + b * t;
            int R = nu + 1;
            var G = new V3[R * segs]; var us = new double[R]; var cs = new double[segs]; var under = new bool[segs]; var tans = new V3[R];
            for (int k = 0; k <= nu; k++)
            {
                double u = 0.5 - 0.5 * Math.Cos(Math.PI * k / nu);
                double x = u * NF; int i = Math.Min(NF - 1, (int)Math.Floor(x)); double t = x - i;
                V3 m = Lv(fm[i], fm[i + 1], t), tg = M.Norm(Lv(ft[i], ft[i + 1], t), ft[i]);
                V3 sv = M.Norm(Lv(fs[i], fs[i + 1], t), fs[i]);
                sv = M.Norm(sv - tg * M.Dot(sv, tg), M.Perp(tg));
                V3 N = M.Norm(M.Cross(tg, sv));
                double sh = BladeOutline(u, o.A, o.Bx, 0, 0, o.heart);   // heart у толстого листа — широкое основание
                double a = o.wid * sh, b = 0.5 * o.thick * Math.Pow(sh, 0.75);
                us[k] = u; tans[k] = tg;
                for (int j = 0; j < segs; j++)
                {
                    double ph = (double)j / segs * M.TAU, c = Math.Cos(ph), sn = Math.Sin(ph);
                    // sharp: сечение — линза с острым краем вместо эллипса (верх и низ сходятся под углом)
                    double y = b * Math.Sign(sn) * Math.Pow(Math.Abs(sn), 1 + o.sharp) + o.fold * a * Math.Abs(c) * 0.25;
                    if (sn < 0) y -= o.keel * b * (1 - Math.Abs(c));
                    else y -= o.channel * b * sn * (1 - Math.Abs(c));
                    V3 q = M.Madd(m, sv, a * c) + N * y;
                    if (q.y < o.floor) q = new V3(q.x, o.floor, q.z);
                    G[k * segs + j] = q;
                    if (k == 0) { cs[j] = c; under[j] = sn < 0; }
                }
            }
            B.Mat(Kind.SOLID, o.rnd, new[] { 0, 0, o.gloss, 0 });
            var nrm = new V3[R * segs];
            for (int k = 1; k < nu; k++)
                for (int j = 0; j < segs; j++)
                {
                    V3 du = G[(k + 1) * segs + j] - G[(k - 1) * segs + j];
                    V3 dp = G[k * segs + (j + 1) % segs] - G[k * segs + (j + segs - 1) % segs];
                    nrm[k * segs + j] = M.Norm(M.Cross(dp, du), tans[k]);
                }
            for (int j = 0; j < segs; j++)
            {
                nrm[nu * segs + j] = M.Norm(nrm[(nu - 1) * segs + j] + tans[nu] * 0.7);
                nrm[j] = M.Norm(nrm[segs + j] + tans[0] * (-0.7));
            }
            int b0 = B.vc;
            for (int k = 0; k <= nu; k++)
            {
                double fb = 0, ff = 0;
                o.fx?.Invoke(us[k], out fb, out ff);
                for (int j = 0; j < segs; j++) B.V(G[k * segs + j], nrm[k * segs + j], o.color(us[k], cs[j], under[j]), fb, ff, us[k], cs[j]);
            }
            for (int k = 0; k < nu; k++)
                for (int j = 0; j < segs; j++)
                {
                    int a = b0 + k * segs + j, b = b0 + (k + 1) * segs + j, c = b0 + k * segs + (j + 1) % segs, dd = b0 + (k + 1) * segs + (j + 1) % segs;
                    B.Tri(a, c, b); B.Tri(c, dd, b);
                }
        }
    }
}
