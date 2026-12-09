// ============================================================================
//  Plant Forge · сборка геометрии под возраст растения (перенос build.js)
//
//  Детализация задаётся в ПИКСЕЛЯХ: для каждого уровня известно, сколько
//  пикселей экрана занимает растение (LODS[i].px). Отсюда у каждого органа —
//  размер на экране, и по нему выбираются число граней, рядов и колец, а
//  главное — ЧЕМ рисовать: геометрией, карточкой к камере, лентой, облаком
//  листвы или шейдером родителя. Каждый орган появляется с нуля и растёт плавно.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Globalization;

namespace PlantForge
{
    public sealed class LodLevel
    {
        public string name;
        public double px, minPxPerM, err, screen, cluster;
    }

    /// <summary>Окружение растения. Стена — вертикальная плоскость z = wallZ позади (растение со стороны большего z).</summary>
    public sealed class PlantEnv
    {
        public bool wall;
        public double wallZ = -0.18;
        public static PlantEnv Wall(double z) => new PlantEnv { wall = true, wallZ = z };
    }

    /// <summary>Решения сборки: сколько граней, рядов и колец, есть ли орган, чем его рисовать. Записанные на возрасте
    /// «на вырост» и повторённые на текущем, они дают две формы одной сетки — шейдер плавно переводит одну в другую.</summary>
    public sealed class BuildPlan
    {
        internal readonly List<int> d = new List<int>(2048);
        internal int i;
        internal bool replay, failed;
        public void Record() { d.Clear(); i = 0; replay = false; failed = false; }
        public void Replay() { i = 0; replay = true; failed = false; }
        /// <summary>Повтор прошёл до конца и ровно по записи.</summary>
        public bool Complete => !failed && (!replay || i == d.Count);
        public int Count => d.Count;
    }

    public struct Bounds3 { public V3 min, max; public bool Valid => !double.IsInfinity(min.x) && !double.IsNaN(min.x); }

    public static class Builder
    {
        /// <summary>Версия генератора формы. Одинаковые вид, зерно и возраст дают одинаковый меш при одной версии;
        /// растёт, когда меняется то, как собирается форма (тогда сохранённые растения могут выглядеть иначе).</summary>
        public const int GeneratorVersion = 8;     // 8 — 0.7: форма листа из лопастей (ушки, пальчатые, вырезы, отверстия), сужение верхушек, плавное отхождение веток

        /// <summary>Возраст, в котором меряется размер растения (от размера зависят выбор уровня и детализация меша):
        /// возраст, округлённый вверх до шага в 2 % основного периода роста. Так размер — функция возраста, а не
        /// истории роста: выросло ли растение постепенно или восстановлено сразу, меш тот же.</summary>
        public static double SizeAge(double age, double days)
        {
            if (!(days > 0)) return age;
            double step = 0.02 * days;
            return Math.Min(days, Math.Ceiling(age / step - 1e-9) * step);
        }

        /// <summary>Уровни детализации: px — высота растения на экране (1080 строк), screen — порог LODGroup.</summary>
        public static readonly LodLevel[] LODS =
        {
            new LodLevel { name = "Вблизи", px = 1350, minPxPerM = 700, err = 0.55, screen = 0.45, cluster = 1 },
            new LodLevel { name = "Средне", px = 486, err = 0.75, screen = 0.14, cluster = 1 },
            new LodLevel { name = "Далеко", px = 151, err = 0.9, screen = 0.045, cluster = 1 },
            new LodLevel { name = "Силуэт", px = 49, err = 1.1, screen = 0.012, cluster = 1.7 },
        };

        // пороги выбора представления, в пикселях на экране
        const double PX_tube = 6.5, PX_thin = 5, PX_thinLen = 4, PX_vein = 3, PX_min = 0.6, PX_leafCluster = 5, PX_cell = 15,
            PX_flowerCard = 14, PX_fruitSprite = 8, PX_needle = 50, PX_star = 10, PX_ribs = 7;

        static readonly V3 SEED_COL = M.SrgbToLinear(M.HexToRgb("#a8875f"));
        const double SEED_R = 0.015, SEED_Y = 0.004;    // семечко: радиус и подъём центра, м
        static readonly V3 WITHERED = M.SrgbToLinear(M.HexToRgb("#8a7458"));
        const double FLOOR = 0;
        /// <summary>Ниже этой высоты пластина листа не уходит — ложится на землю (лист розетки прижат к почве, а не под ней).</summary>
        const double LeafFloor = FLOOR + 0.0015;

        static int ArcSegs(double lenPx, double ang, double err, int max) =>
            (lenPx > 0 && ang > 1e-4) ? (int)M.Clamp(Math.Ceiling(Math.Sqrt(lenPx * ang / (8 * err))), 1, max) : 1;
        static int RingSegs(double rPx, double err, int min, int max) =>
            (int)M.Clamp(Math.Ceiling(Math.PI * Math.Sqrt(Math.Max(0, rPx) / (3.2 * err))), min, max);
        static int RoundI(double x) => (int)M.JsRound(x);

        // направление не уводит точку p под пол: опускаться не ниже fy на длине L
        static V3 KeepAbove(V3 d, V3 p, double L, double fy)
        {
            if (p.y + d.y * L >= fy) return d;
            double need = M.Clamp((fy - p.y) / Math.Max(L, 1e-6), -1, 0.35);
            if (d.y >= need) return d;
            double h = M.Hypot(d.x, d.z);
            V3 hd = h > 1e-6 ? new V3(d.x / h, 0, d.z / h) : V3.X;
            double c = Math.Sqrt(Math.Max(0, 1 - need * need));
            return new V3(hd.x * c, need, hd.z * c);
        }
        // направление не уходит внутрь поверхности с нормалью n
        static V3 KeepOut(V3 d, V3 n, double minDot)
        {
            double c = M.Dot(d, n);
            if (c >= minDot) return d;
            return M.TurnBy(d, n, Math.Acos(M.Clamp(c, -1, 1)) - Math.Acos(minDot));
        }

        // Упрощение кривой трубки: убираем кольца, без которых силуэт, толщина и цвет меняются меньше чем на err пикселя
        static List<int> SimplifyCurve(List<V3> cs, List<V3> ts, List<double> rads, List<V3> cols, List<double> arcs, double pxm, double err)
        {
            int N = cs.Count;
            var keep = new List<int> { 0 };
            if (N <= 2) { for (int j = 1; j < N; j++) keep.Add(j); return keep; }
            double tol = err / pxm, tolR = err * 0.7 / pxm;
            int i = 0;
            while (i < N - 1)
            {
                int j = i + 1;
                while (j + 1 < N)
                {
                    int jn = j + 1;
                    double span = Math.Max(1e-9, arcs[jn] - arcs[i]);
                    bool ok = M.AngleBetween(ts[i], ts[jn]) < 0.6;
                    for (int l = i + 1; ok && l < jn; l++)
                    {
                        double t = (arcs[l] - arcs[i]) / span;
                        V3 pl = cs[i] * (1 - t) + cs[jn] * t;
                        if (M.Len(cs[l] - pl) > tol || Math.Abs(rads[l] - M.Lerp(rads[i], rads[jn], t)) > tolR) ok = false;
                        else for (int c = 0; c < 3 && ok; c++) if (Math.Abs(cols[l][c] - M.Lerp(cols[i][c], cols[jn][c], t)) > 0.025) ok = false;
                    }
                    if (!ok) break;
                    j = jn;
                }
                keep.Add(j); i = j;
            }
            return keep;
        }
        static List<T> Pick<T>(List<T> a, List<int> keep) { var r = new List<T>(keep.Count); foreach (int i in keep) r.Add(a[i]); return r; }

        // ---------- размер растения (быстрый проход без геометрии) ----------
        public static Bounds3 MeasurePlant(PlantInstance inst, double ageDays, PlantEnv env = null)
        {
            var B = new MeshBuilder();
            Run(inst, ageDays, B, 1, 1, 1, true, 1, env);
            return new Bounds3 { min = B.min, max = B.max };
        }
        public static double PlantSize(Bounds3 b)
        {
            if (!b.Valid) return 0.05;
            return Math.Max(0.05, Math.Max(Math.Max(b.max.y - Math.Min(0, b.min.y), b.max.x - b.min.x), b.max.z - b.min.z));
        }
        /// <summary>Сколько пикселей на метр получит растение такого размера на уровне lod.</summary>
        public static double PxPerMeter(int lod, double size, double detail = 1)
        {
            var L = LODS[Math.Max(0, Math.Min(LODS.Length - 1, lod))];
            double p = L.px * detail / Math.Max(0.05, size);
            if (L.minPxPerM > 0) p = Math.Max(p, L.minPxPerM * detail);
            return p;
        }

        /// <summary>Собрать меш растения в возрасте ageDays на уровне lod. size ≤ 0 — измерить самому.</summary>
        public static MeshBuilder BuildMesh(PlantInstance inst, double ageDays, int lod, double size = 0, double detail = 1, PlantEnv env = null, MeshBuilder builder = null, BuildPlan plan = null)
        {
            var B = builder ?? new MeshBuilder();
            B.Clear();
            lod = Math.Max(0, Math.Min(LODS.Length - 1, lod));
            if (!(size > 0)) size = PlantSize(MeasurePlant(inst, ageDays, env));
            double pxm = PxPerMeter(lod, size, detail > 0 ? detail : 1);
            Run(inst, ageDays, B, pxm, LODS[lod].err, LODS[lod].cluster, false, size, env, plan);
            B.lod = lod; B.pxm = pxm; B.size = size;
            return B;
        }

        /// <summary>Две формы одной сетки для плавного роста: bB — в возрасте ageB («на вырост»), bA — в возрасте ageA
        /// (сейчас) с теми же решениями. Органы, которых в ageA ещё нет, в bA сжаты в точку появления.
        /// false — сетки не совпали (тогда bB всё равно годен как обычный меш).</summary>
        public static bool BuildMorph(PlantInstance inst, double ageA, double ageB, int lod, double size, double detail, PlantEnv env, MeshBuilder bA, MeshBuilder bB, BuildPlan plan)
        {
            plan.Record();
            BuildMesh(inst, ageB, lod, size, detail, env, bB, plan);
            plan.Replay();
            BuildMesh(inst, ageA, lod, bB.size, detail, env, bA, plan);
            if (!plan.Complete || bA.vc != bB.vc || bA.indices.Count != bB.indices.Count || bA.indicesImp.Count != bB.indicesImp.Count) return false;
            for (int i = 0; i < bA.indices.Count; i++) if (bA.indices[i] != bB.indices[i]) return false;
            for (int i = 0; i < bA.indicesImp.Count; i++) if (bA.indicesImp[i] != bB.indicesImp[i]) return false;
            var va = bA.verts; var vb = bB.verts;
            for (int i = 0; i < bA.vc; i++)
            {
                ref var a = ref va[i]; ref var b = ref vb[i];
                if (a.kind != b.kind || a.part != b.part) return false;
                // ещё не появившийся орган: точка вместо формы — без NaN (нормаль и размер — от формы «на вырост»)
                if (!(Fin(a.px) && Fin(a.py) && Fin(a.pz))) { a.px = b.px; a.py = b.py; a.pz = b.pz; }
                if (!(Fin(a.nx) && Fin(a.ny) && Fin(a.nz)) || a.nx * a.nx + a.ny * a.ny + a.nz * a.nz < 1e-12f) { a.nx = b.nx; a.ny = b.ny; a.nz = b.nz; }
                if (!Fin(a.u)) a.u = b.u;
                if (!Fin(a.fb)) a.fb = b.fb;
                if (!Fin(a.ff)) a.ff = b.ff;
                if (!Fin(a.s0)) a.s0 = 0;
                if (!Fin(a.s1)) a.s1 = 0;
                if (!Fin(a.s2)) a.s2 = 0;
            }
            return true;
        }
        static bool Fin(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        sealed class Foliage { public V3 p, col, light; public int n, pi; public bool strand; public float surf = 1f; public double len, area, fb, xx, xy, xz, yy, yz, zz; }
        sealed class TinyGroup { public int n; public V3 sum, first, last, dir, col, col2; public double H, W, fx; public Organ o; }

        sealed class Ctx
        {
            public double age, pxm, err, cluster, size, cell;
            public string leafAxis;     // облака листвы этой плети отдельно от соседних
            public MeshBuilder B;
            public bool measure, wall;
            public double wallZ;
            public readonly List<string> folKeys = new List<string>();
            public readonly Dictionary<string, Foliage> foliage = new Dictionary<string, Foliage>();
            public readonly Dictionary<Organ, double> mass = new Dictionary<Organ, double>();
            public readonly Dictionary<Organ, double> r0 = new Dictionary<Organ, double>();
            public BuildPlan plan;      // запись / повтор решений (плавный рост); null — обычная сборка
        }

        // ---------- решения сборки: запись на возрасте «на вырост», повтор на текущем ----------
        static int D(Ctx c, int v)
        {
            var p = c.plan;
            if (p == null) return v;
            if (!p.replay) { p.d.Add(v); return v; }
            if (p.i >= p.d.Count) { p.failed = true; return v; }
            return p.d[p.i++];
        }
        static bool D(Ctx c, bool v) => D(c, v ? 1 : 0) != 0;

        // орган начинает рисоваться: его часть, поверхность для шейдера, разброс цвета, тень в кроне по вершинам
        static void Begin(Ctx ctx, Organ o, bool vertexShade)
        {
            var B = ctx.B;
            B.part = o.pi;
            B.surf = MeshBuilder.SurfCode(o.gloss, o.sharp, o.sheen, o.soft);
            double cv = o.colorVar;
            if (cv > 0)
            {
                double h1 = Frac(o.rnd * 7919.31 + 0.13), h2 = Frac(o.rnd * 3571.77 + 0.37);
                double v = 1 + (h1 - 0.5) * 0.24 * cv, hue = (h2 - 0.5) * cv;
                B.cmR = v * (1 + hue * 0.10); B.cmG = v * (1 + hue * 0.05); B.cmB = v * (1 - hue * 0.14);
            }
            else B.cmR = B.cmG = B.cmB = 1;
            B.shadeK = vertexShade ? o.shade : 0;
            B.shadeS = ctx.size;
        }
        static double Frac(double x) => x - Math.Floor(x);
        static List<int> DKeep(Ctx c, List<int> keep)
        {
            if (c.plan == null) return keep;
            int n = D(c, keep.Count);
            if (!c.plan.replay) { foreach (int k in keep) D(c, k); return keep; }
            var r = new List<int>(n);
            for (int i = 0; i < n; i++) r.Add(D(c, 0));
            return r;
        }

        static void Run(PlantInstance inst, double age, MeshBuilder B, double pxm, double err, double cluster, bool measure, double size, PlantEnv env, BuildPlan plan = null)
        {
            var ctx = new Ctx
            {
                age = age, B = B, pxm = pxm, err = err, cluster = cluster > 0 ? cluster : 1, measure = measure, size = size > 0 ? size : 1,
                wall = env != null && env.wall, wallZ = env != null ? env.wallZ : 0, cell = PX_cell / pxm, plan = measure ? null : plan,
            };
            // семечко: лежит, пока не поднимется росток, потом уходит в землю
            // (в метрах: семечко ~3 см — крупнее настоящего, чтобы было видно, но не с яблоко)
            double seedS = 1 - M.Smooth((age - inst.root.birth - 0.15) / 0.5);
            if (D(ctx, seedS > 0.01))
            {
                B.part = 0; B.NoSurface();
                if (ctx.measure) B.Grow(new V3(0, SEED_Y * seedS, 0), SEED_R * seedS);
                else if (D(ctx, SEED_R * seedS * ctx.pxm > PX_min))
                {
                    int segs = D(ctx, RingSegs(SEED_R * seedS * ctx.pxm, ctx.err, 5, 14)), rows = D(ctx, (int)M.Clamp(RoundI(segs / 2.0), 3, 6));
                    var prof = new double[rows + 1][];
                    for (int k = 0; k <= rows; k++)
                    {
                        double a = -Math.PI / 2 + (double)k / rows * Math.PI;
                        prof[k] = new[] { SEED_R * Math.Cos(a) * seedS, SEED_R * 0.64 * Math.Sin(a) * seedS + SEED_Y * seedS };
                    }
                    B.Mat(Kind.SOLID, 0.5, new double[] { 0, 0, 0.25, 0 });
                    Emit.Lathe(B, V3.Zero, V3.Up, V3.X, V3.Z, prof, segs, _ => SEED_COL, 0);
                }
            }
            BuildAxis(ctx, inst.root, new V3(0, -0.03, 0), V3.Up, V3.X, 0, 0);
            if (!ctx.measure) EmitFoliage(ctx);
        }

        // ---------- масса плодов, которые несёт орган (для прогиба) ----------
        static double OrganMass(Ctx ctx, Organ o)
        {
            if (ctx.mass.TryGetValue(o, out double c)) return c;
            double w = 0;
            if (ctx.age > o.birth)
            {
                if (o is FruitOrgan f)
                {
                    double R = f.size * Math.Pow(M.Grow(ctx.age, f.birth, f.dur), 0.9);
                    w = 4.19 * R * R * R * 1000 * f.elong * Math.Max(1, f.grains * 0.6);
                }
                else if (o.kids != null) foreach (var kd in o.kids) w += OrganMass(ctx, kd.o);
            }
            ctx.mass[o] = w;
            return w;
        }
        // ---------- текущая толщина оси у основания (с учётом правила да Винчи) ----------
        static double AxisBaseR(Ctx ctx, AxisOrgan o)
        {
            if (ctx.r0.TryGetValue(o, out double c)) return c;
            double r = 0;
            if (ctx.age > o.birth)
            {
                double cur = 0;
                foreach (var sg in o.segs) cur += sg.len * M.Grow(ctx.age, sg.birth, sg.dur);
                double sp = M.Smooth(cur / o.finalLen), em = M.Smooth((ctx.age - o.birth) / Math.Max(0.05, o.segs[0].dur * 0.7));
                r = o.radius * M.Lerp(0.25, 1, sp) * em * (o.profile != null && o.profile.Count > 0 ? Math.Max(0.02, M.EvalCurve(o.profile, 0)) : 1);
                if (o.pipe > 0)
                {
                    double r1 = o.radius * o.tip * M.Lerp(0.6, 1, sp) * em;
                    double s2 = r1 * r1;
                    foreach (var kd in o.kids) if (kd.o is AxisOrgan ka) { double rk = AxisBaseR(ctx, ka); s2 += rk * rk; }
                    r = Math.Max(r, o.pipe * Math.Sqrt(s2));
                }
            }
            ctx.r0[o] = r;
            return r;
        }

        struct At { public V3 p, t, n, b; public double r, fx; }

        // ---------- ось: стебель / ветка / ствол / тело кактуса / лоза ----------
        static void BuildAxis(Ctx ctx, AxisOrgan o, V3 P0, V3 d0, V3 n0, double rMax, double fxBase, V3 tan0 = default)
        {
            double age = ctx.age, pxm = ctx.pxm, err = ctx.err;
            var B = ctx.B;
            if (!D(ctx, age > o.birth)) return;
            int n = o.n; var segs = o.segs;
            var ls = new double[n]; var gs = new double[n];
            int m = 0; double cur = 0;
            for (int i = 0; i < n; i++)
            {
                double g = M.Grow(age, segs[i].birth, segs[i].dur);
                gs[i] = g; ls[i] = segs[i].len * g; cur += ls[i];
                if (age > segs[i].birth) m = i + 1;
            }
            m = D(ctx, m);
            if (m == 0) return;
            Begin(ctx, o, true);

            // собственная толщина: с нуля, не толще родителя, конус к верхушке, профиль, расширение у основания
            double sp = M.Smooth(cur / o.finalLen);
            double emerge = M.Smooth((age - o.birth) / Math.Max(0.05, segs[0].dur * 0.7));
            double r0 = o.radius * M.Lerp(0.25, 1, sp) * emerge;
            if (rMax != 0) r0 = Math.Min(r0, rMax * 0.68);
            double r1 = Math.Min(o.radius * o.tip * M.Lerp(0.6, 1, sp) * emerge, r0 * Math.Max(1, o.tip));
            double total = Math.Max(cur, 1e-5);
            // верхушка: если на ней сидит лист или ветка — ось сужается к его черешку (без «среза» вокруг);
            // если пусто — сужается в почку («Заострённая верхушка»)
            // (ещё не появившийся орган на верхушке — почка: она тоже сужается)
            bool tipKid = false;
            double tipTo = -1;
            if (m == n)
                foreach (var kd in o.kids)
                {
                    if (kd.seg != n - 1 || kd.frac != 1 || age <= kd.o.birth) continue;
                    tipKid = true;
                    if (kd.angle >= 0.6) continue;
                    if (kd.o is LeafOrgan lk) tipTo = Math.Max(tipTo, M.Clamp(lk.petiole > 0 ? lk.petioleWidth : r1 * 0.5, r1 * 0.35, r1));
                    else if (kd.o is AxisOrgan ak) tipTo = Math.Max(tipTo, AxisBaseR(ctx, ak) * 1.15);
                }
            double tipLen = Math.Min(total * 0.3, Math.Max(r1 * 3.5, total * 0.03));
            // заострение — у тонких осей; толстое тело (кактус, короткий стебель розетки) и рёбра остаются с куполом
            double pointK = tipKid || o.ribs > 0 ? 0 : o.point * M.Smooth((total / Math.Max(r0, 1e-6) - 6) / 10);
            double OwnR(double arcA)
            {
                double t = M.Clamp01(arcA / total);
                double r = r1 + (r0 - r1) * Math.Pow(1 - t, 0.8);
                if (o.profile != null && o.profile.Count > 0) r *= Math.Max(0.02, M.EvalCurve(o.profile, t));
                if (o.flare != 0) r *= 1 + o.flare * Math.Exp(-arcA / Math.Max(0.01, o.radius * 1.2));
                if (arcA > total - tipLen)
                {
                    double q = M.Smooth((arcA - (total - tipLen)) / tipLen);
                    if (tipTo > 0) r = M.Lerp(r, Math.Min(r, tipTo), q);
                    else if (pointK > 0) r *= 1 - 0.8 * pointK * q;
                }
                return r;
            }

            // нагрузка плодами за каждым междоузлием (для прогиба)
            double[] loads = null;
            if (o.sag > 0)
            {
                loads = new double[n];
                foreach (var kd in o.kids)
                {
                    double w = OrganMass(ctx, kd.o);
                    if (w > 0) for (int i = 0; i <= Math.Min(kd.seg, n - 1); i++) loads[i] += w;
                }
            }

            // направления междоузлий: изгиб, спираль, завиток, свет/вес, опора, прогиб, извилистость, пол
            var bendDir = new V3(Math.Cos(o.bendAz), 0, Math.Sin(o.bendAz));
            V3 k = M.Norm(M.Cross(d0, M.Norm(bendDir - d0 * M.Dot(bendDir, d0), M.Perp(d0))), M.Perp(d0));
            V3 gT = o.gravity >= 0 ? V3.Up : V3.Down;
            double gA = Math.Abs(o.gravity) * 0.5 / Math.Sqrt(n);
            // лазающая ось без опоры не держит себя — никнет и стелется; на опоре растёт как задано
            double gFree = o.climb > 0 ? M.Lerp(o.gravity, -0.45, o.climb) : o.gravity;
            var pts = new List<V3> { P0 }; var dirs = new List<V3>(); var arcN = new List<double> { 0 };
            V3 d = d0, p = P0; double arc = 0;
            for (int i = 0; i < m; i++)
            {
                double s = (i + 0.5) / n, g = gs[i], L = Math.Max(ls[i], 1e-5);
                if (o.helix != 0) k = M.Rot(k, d, o.helix / n);
                double cw = o.coil != 0 ? (Math.Pow((i + 1.0) / n, 3) - Math.Pow((double)i / n, 3)) * o.coil * g : 0;
                d = M.Rot(d, k, o.curvature / n * (0.5 + s) + (1 - g) * o.nod + cw);
                // опора-стена: вдали — тянется к ней, рядом — подходит под углом, на стене — ползёт вдоль неё
                bool held = false;
                if (o.climb > 0)
                {
                    double g2 = gFree;
                    if (ctx.wall)
                    {
                        double wz = ctx.wallZ + Math.Max(0.003, OwnR(arc + L) * 1.1), gap = p.z - wz;
                        V3 along = M.Norm(new V3(d.x, d.y + 0.03 * o.climb, 0), V3.Up);
                        if (gap < 0.04) { d = M.TurnBy(d, along, o.climb * 0.7); held = true; g2 = Math.Max(0, o.gravity); }
                        else if (gap < 0.45) { d = M.TurnBy(d, M.Norm(along + new V3(0, 0, -0.6)), o.climb * 0.35); g2 = o.gravity; }
                        else d = M.TurnBy(d, new V3(0, 0, -1), o.climb * 0.15);
                    }
                    gT = g2 >= 0 ? V3.Up : V3.Down; gA = Math.Abs(g2) * 0.5 / Math.Sqrt(n);
                }
                if (gA > 0) d = M.TurnToward(d, gT, gA);
                if (loads != null && loads[i] > 0)
                {
                    double rr = Math.Max(1e-4, OwnR(arc + L * 0.5));
                    double stiff = 0.05 * Math.Pow(rr / 0.005, 3);
                    d = M.TurnBy(d, V3.Down, o.sag * (held ? 0.35 : 1.4) / n * loads[i] / (loads[i] + stiff));
                }
                if (segs[i].wobAng != 0) { V3 pn = M.Perp(d); d = M.Rot(d, M.AzDir(pn, M.Cross(d, pn), segs[i].wobA), segs[i].wobAng); }
                if (ctx.wall)
                {
                    double wz = ctx.wallZ + Math.Max(0.003, OwnR(arc + L) * 1.1);
                    if (p.z + d.z * L < wz) d = M.Norm(new V3(d.x, d.y, (wz - p.z) / L), d);
                }
                d = M.Norm(KeepAbove(d, p, L, FLOOR + Math.Max(0.002, OwnR(arc + L) * 0.9)), d);
                k = M.Norm(k - d * M.Dot(k, d), M.Perp(d));
                dirs.Add(d); p = M.Madd(p, d, L); pts.Add(p); arc += L; arcN.Add(arc);
            }

            // правило да Винчи: ниже каждой ветки ось толще на её «трубку»
            List<double[]> pipeKids = null;
            if (o.pipe > 0)
            {
                pipeKids = new List<double[]>();
                foreach (var kd in o.kids)
                    if (kd.o is AxisOrgan ka && kd.seg < m && age > kd.o.birth)
                    {
                        double rk = AxisBaseR(ctx, ka);
                        if (rk > 0) pipeKids.Add(new[] { arcN[kd.seg] + kd.frac * ls[kd.seg], rk * rk, Math.Max(rk * 2.5, 0.008) });
                    }
            }
            double RadiusAt(double a)
            {
                double r = OwnR(a);
                if (pipeKids != null)
                {
                    double s2 = r1 * r1;
                    foreach (var pk in pipeKids) s2 += pk[1] * (1 - M.Smooth((a - pk[0] + pk[2]) / (1.5 * pk[2])));
                    r = Math.Max(r, o.pipe * Math.Sqrt(s2));
                }
                return rMax != 0 ? Math.Min(r, rMax * 0.7) : r;
            }

            // касательные в узлах и число отрезков в каждом междоузлии — по пикселям
            var tg = new V3[m + 1];
            for (int i = 0; i <= m; i++) tg[i] = i == 0 ? M.Norm(d0 + dirs[0], dirs[0]) : (i < m ? M.Norm(dirs[i - 1] + dirs[i], dirs[i]) : dirs[m - 1]);
            // плавное отхождение: ветка выходит почти вдоль родителя и дугой уходит на свой угол
            if (o.smoothJoin > 0 && M.Dot(tan0, tan0) > 0.5)
            {
                double kj = 0.75 * o.smoothJoin;
                tg[0] = M.Norm(tg[0] * (1 - kj) + tan0 * kj, tg[0]);
            }
            var S = new int[m]; var nodeIdx = new List<int> { 0 };
            for (int i = 0; i < m; i++)
            {
                int si = 1;
                if (!ctx.measure)
                {
                    si = ArcSegs(ls[i] * pxm, M.AngleBetween(tg[i], tg[i + 1]), err * (o.radius * pxm < 1.5 ? 3 : 1), 10);
                    double a0 = arcN[i], a1 = arcN[i + 1];
                    double dev = Math.Abs(RadiusAt((a0 + a1) / 2) - (RadiusAt(a0) + RadiusAt(a1)) / 2) * pxm;
                    if (dev > err) si = Math.Max(si, (int)M.Clamp(Math.Ceiling(Math.Sqrt(dev / err)), 1, 10));
                }
                si = D(ctx, si);
                S[i] = si; nodeIdx.Add(nodeIdx[i] + si);
            }
            var cs = new List<V3>(); var ts = new List<V3>(); var arcs = new List<double>(); var nodeOf = new List<int>(); var nodeDist = new List<double>();
            for (int i = 0; i < m; i++)
            {
                double L = Math.Max(ls[i], 1e-5);
                V3 t0 = tg[i] * L, t1 = tg[i + 1] * L;
                for (int q = i == 0 ? 0 : 1; q <= S[i]; q++)
                {
                    double f = (double)q / S[i];
                    M.Hermite(pts[i], t0, pts[i + 1], t1, f, out V3 pos, out V3 tan);
                    cs.Add(pos); ts.Add(M.Norm(tan, dirs[i])); arcs.Add(arcN[i] + f * L);
                    nodeOf.Add(f <= 0.5 ? i : i + 1); nodeDist.Add((f <= 0.5 ? f : 1 - f) * L);
                }
            }
            var ns = new List<V3>(cs.Count); var bs = new List<V3>(cs.Count);
            V3 nn = n0;
            for (int j = 0; j < cs.Count; j++)
            {
                nn = M.Norm(nn - ts[j] * M.Dot(nn, ts[j]), M.Perp(ts[j]));
                ns.Add(nn); bs.Add(M.Cross(ts[j], nn));
            }

            // утолщения в узлах, где сидят органы
            var swellN = new double[n + 1];
            if (o.swell > 0)
                foreach (var kd in o.kids)
                    if (kd.frac == 1 && kd.seg + 1 < n && age > kd.o.birth)
                        swellN[kd.seg + 1] = Math.Max(swellN[kd.seg + 1], M.Grow(age, kd.o.birth, kd.o.SwellDur));
            double youngLen = Math.Max(0.02, Math.Min(0.3, o.finalLen * 0.25));
            var rads = new List<double>(cs.Count); var cols = new List<V3>(cs.Count); var fx = new List<double>(cs.Count);
            double maxR = 0;
            for (int j = 0; j < cs.Count; j++)
            {
                double r = RadiusAt(arcs[j]);
                double sw = swellN[nodeOf[j]];
                if (sw > 0) r *= 1 + sw * o.swell * Math.Exp(-Math.Pow(nodeDist[j] / (2.2 * Math.Max(r, 1e-4)), 2));
                rads.Add(r); maxR = Math.Max(maxR, r);
                V3 c = M.MixC(o.colBase, o.col, M.Smooth(arcs[j] / o.finalLen * 3));
                c = M.MixC(c, o.colYoung, M.Smooth(1 - (arc - arcs[j]) / youngLen) * 0.45);
                cols.Add(c);
                fx.Add(fxBase + arcs[j] * o.sway * 0.9);
            }
            double rLast = rads[rads.Count - 1];
            double capH = tipTo > 0 ? rLast * 0.3 : rLast * (0.35 + 0.75 * o.cap + 1.4 * pointK);
            capH = D(ctx, capH > 0) ? Math.Max(capH, 1e-7) : 0;
            double ribDepthPx = o.ribs > 0 ? maxR * o.ribDepth * pxm : 0;
            bool realRibs = !ctx.measure && D(ctx, ribDepthPx >= PX_ribs);

            if (ctx.measure)
            {
                for (int j = 0; j < cs.Count; j++) B.Grow(cs[j], rads[j]);
            }
            else
            {
                double rPx = maxR * pxm;
                var keep = DKeep(ctx, SimplifyCurve(cs, ts, rads, cols, arcs, pxm, err));
                var T = new TubeData
                {
                    cs = Pick(cs, keep), ts = Pick(ts, keep), ns = Pick(ns, keep), bs = Pick(bs, keep), rads = Pick(rads, keep),
                    cols = Pick(cols, keep), fx = Pick(fx, keep), arcs = Pick(arcs, keep),
                };
                if (D(ctx, rPx < PX_tube))
                {
                    if (D(ctx, arc * pxm >= 1.5 && rPx >= 0.3))
                    {
                        // кончик ленты — ещё одна точка за концом: сужение вместо обрыва (у трубки это купол)
                        if (capH > 0)
                        {
                            int L = T.cs.Count - 1;
                            T.cs.Add(M.Madd(T.cs[L], T.ts[L], capH * 0.85)); T.ts.Add(T.ts[L]); T.rads.Add(T.rads[L] * 0.35);
                            T.cols.Add(T.cols[L]); T.fx.Add(T.fx[L]); T.arcs.Add(T.arcs[L] + capH * 0.85);
                        }
                        Emit.Ribbon(B, T.cs, T.ts, T.rads, T.cols, T.fx, T.arcs, o.rnd);
                    }
                }
                else
                {
                    int radial = RingSegs(rPx, err, 3, 24);
                    if (realRibs) radial = Math.Max(radial, o.ribs * (ribDepthPx > 25 ? 4 : 3));
                    radial = D(ctx, radial);
                    int capRings = D(ctx, (int)M.Clamp(RoundI(Math.Sqrt(rLast * pxm / 4)), 1, 5));
                    AreoleParams(ctx, o, cur, out double arOff, out double arSpacing, out double arSize);
                    double barkFreq = M.Clamp(M.JsRound(M.TAU * r0 / 0.025), 4, 16);
                    B.Mat(Kind.SOLID, o.rnd,
                        new[] { o.bark, o.bark > 0 ? barkFreq : arOff, 0, o.ribs > 0 ? (realRibs ? -o.ribDepth : o.ribDepth) : 0 },
                        new[] { (double)o.ribs, o.ribPhase, arSpacing, arSize });
                    Emit.Tube(B, T, radial, realRibs ? o.ribs : 0, o.ribDepth, o.ribPhase, capH, capRings);
                }
            }

            // дети
            At SampleAt(int seg, double frac)
            {
                double x = M.Clamp(nodeIdx[seg] + frac * S[seg], 0, cs.Count - 1);
                int i0 = (int)Math.Floor(x), i1 = Math.Min(i0 + 1, cs.Count - 1);
                double t = x - i0;
                V3 pp = cs[i0] * (1 - t) + cs[i1] * t;
                V3 tgv = M.Norm(ts[i0] * (1 - t) + ts[i1] * t, ts[i0]);
                V3 nv = ns[i0] * (1 - t) + ns[i1] * t;
                nv = M.Norm(nv - tgv * M.Dot(nv, tgv), M.Perp(tgv));
                return new At { p = pp, t = tgv, n = nv, b = M.Cross(tgv, nv), r = M.Lerp(rads[i0], rads[i1], t), fx = M.Lerp(fx[i0], fx[i1], t) };
            }
            bool capped = m == n && capH > 0;
            var tinyKeys = new List<int>(); var tiny = new Dictionary<int, TinyGroup>();
            void AddTiny(Organ ko, V3 c, V3 dir, double H, double W, V3 col, V3 col2, double fxv)
            {
                if (!tiny.TryGetValue(ko.pi, out var e))
                {
                    e = new TinyGroup { n = 0, sum = V3.Zero, first = c, last = c, dir = dir, H = 0, W = 0, col = V3.Zero, fx = 0, o = ko, col2 = col2 };
                    tiny[ko.pi] = e; tinyKeys.Add(ko.pi);
                }
                e.n++; e.sum = e.sum + c; e.last = c; e.H = Math.Max(e.H, H); e.W = Math.Max(e.W, W);
                e.col = e.col + col; e.fx += fxv;
            }
            foreach (var kd in o.kids)
            {
                if (!D(ctx, kd.seg < m && age > kd.o.birth)) continue;
                var at = SampleAt(kd.seg, kd.frac);
                V3 A = at.t, O = M.AzDir(at.n, at.b, kd.az);
                double sr = at.r * (realRibs || ctx.measure ? Emit.RibS(kd.az, o.ribs, o.ribDepth, o.ribPhase) : 1);
                bool atTip = kd.seg == n - 1 && kd.frac == 1 && m == n;
                // на верхушке с куполом орган садится прямо на поверхность купола
                bool hasBase = false; V3 bse = V3.Zero, surfN = O;
                if (atTip && capped)
                {
                    double phi = Math.Atan(Math.Tan(Math.Min(kd.angle, 1.45)) * Math.Max(sr, 1e-5) / Math.Max(capH, 1e-5));
                    bse = M.Madd(at.p, A, capH * Math.Cos(phi)) + O * (sr * Math.Sin(phi)); hasBase = true;
                    surfN = M.Norm(A * (Math.Cos(phi) / Math.Max(capH, 1e-6)) + O * (Math.Sin(phi) / Math.Max(sr, 1e-6)), A);
                }
                else if (atTip && kd.angle < 0.2) { bse = at.p; hasBase = true; surfN = A; }
                V3 dir = M.Rot(A, M.Norm(M.Cross(A, O), M.Perp(A)), kd.angle);
                switch (kd.o)
                {
                    case AxisOrgan ka:
                    {
                        V3 d2 = dir;
                        if (ctx.wall && at.p.z - ctx.wallZ < 0.45)
                        {
                            if (ka.climb > 0)
                            {
                                // лазающая ветка у стены сразу ложится в её плоскость: азимут превращается в наклон вбок
                                V3 Ap = M.Norm(new V3(A.x, A.y, 0), V3.Up);
                                double al = kd.angle * Math.Asin(Math.Sin(kd.az)) * 2 / Math.PI;
                                // на лежачем родителе светолюбивая ветка встаёт со стороны неба, висячая — с другой
                                if (ka.gravity != 0 && Math.Abs(Ap.y) < 0.7) al = Math.Abs(al) * (Ap.x * ka.gravity >= 0 ? 1 : -1);
                                double c = Math.Cos(al), s = Math.Sin(al);
                                d2 = M.TurnBy(dir, new V3(Ap.x * c - Ap.y * s, Ap.x * s + Ap.y * c, 0), ka.climb * 3);
                            }
                            else if (ka.gravity < 0 && at.p.z - ctx.wallZ < 0.25) d2 = KeepOut(dir, V3.Z, 0.7);   // гроздь висит перед листвой
                        }
                        // развилка на верхушке: ветка начинается внутри ствола, сбоку от оси — плавная «рогатка»
                        BuildAxis(ctx, ka, atTip ? M.Madd(M.Madd(at.p, O, sr * 0.32), A, -sr * 0.45) : M.Madd(at.p, O, sr * 0.15), d2, O, at.r, at.fx, A);
                        break;
                    }
                    case LeafOrgan lo:
                        // листья длинной плети (плющ, лоза) собираются в облака отдельно от соседних плетей — плети не сливаются в пятно
                        ctx.leafAxis = (o.climb > 0 && o.finalLen > ctx.cell) || o.finalLen > ctx.cell * 2.5 ? o.seed.ToString(CultureInfo.InvariantCulture) : null;
                        // лист на верхушке почти вдоль оси — её продолжение: черешок начинается толщиной верхушки
                        BuildLeaf(ctx, lo, hasBase ? bse : at.p, hasBase ? at.r * 0.85 : sr, A, O, kd.angle, at.fx, atTip && hasBase && kd.angle < 0.6 ? at.r : 0);
                        ctx.leafAxis = null;
                        break;
                    case FlowerOrgan fo:
                    {
                        if (D(ctx, TinyFlowerSize(ctx, fo, out double tW, out double tH, out V3 tCol)))
                        {
                            // крохотный цветок (или плод на нём) — в общую гроздь с соседями по этой оси
                            V3 fb0 = hasBase ? bse : M.Madd(at.p, O, sr * 0.9);
                            AddTiny(fo, M.Madd(fb0, dir, tH / 2), dir, tH, tW, tCol, fo.sepalCol, at.fx);
                            break;
                        }
                        double rT = Math.Min(atTip ? at.r : at.r * 0.5, fo.size * 0.1 + 0.004);
                        V3 fb = hasBase ? M.Madd(bse, surfN, -Math.Min(capH != 0 ? capH : rT, rT) * 0.8) : M.Madd(at.p, O, sr * 0.8);
                        // лепестки не протыкают родителя, если родитель — крупное тело (кактус), а не стебелёк
                        BuildFlower(ctx, fo, fb, dir, rT, at.fx, at.r > fo.size * 0.4, surfN);
                        break;
                    }
                    case FruitOrgan fr:
                    {
                        V3 fb = hasBase ? bse : M.Madd(at.p, O, sr * 0.9);
                        if (!D(ctx, TinyFruitSize(ctx, fr, out double tW, out double tH, out V3 tCol))) { BuildFruit(ctx, fr, fb, dir, at.fx); break; }
                        AddTiny(fr, M.Madd(fb, dir, tH / 2), dir, tH, tW, tCol, fr.awnCol, at.fx);
                        break;
                    }
                    case SpinesOrgan so:
                        BuildSpines(ctx, so, hasBase ? bse : M.Madd(at.p, O, sr), hasBase ? surfN : dir, A, at.fx);
                        break;
                }
            }
            // колос / гроздь вдали: одна вытянутая карточка вдоль всех крохотных колосков
            foreach (int key in tinyKeys)
            {
                var e = tiny[key];
                V3 ax = e.last - e.first; double span = M.Len(ax);
                double halfH = span / 2 + e.H / 2, halfW = e.W * 1.5;
                if (D(ctx, Math.Max(halfW, halfH) * pxm < PX_min)) continue;
                Begin(ctx, e.o, false);
                Emit.Sprite(B, e.sum * (1.0 / e.n), span > 1e-6 ? ax * (1 / span) : e.dir, halfW, halfH, e.col * (1.0 / e.n),
                    Spr.BERRY + Spr.AXIAL, 0, e.col2, 0, e.o.rnd, e.fx / e.n, 0);
            }
        }

        // цветок вдали: головка и плод на ней мельче трёх пикселей — размеры для слияния в гроздь
        static bool TinyFlowerSize(Ctx ctx, FlowerOrgan o, out double W, out double H, out V3 col)
        {
            W = 0; H = 0; col = o.sepalCol;
            double age = ctx.age, pxm = ctx.pxm;
            if (ctx.measure || age <= o.birth) return false;
            double fg = 0; bool hasCol = false;
            foreach (var kd in o.kids)
            {
                if (!(kd.o is FruitOrgan fr) || age <= fr.birth) continue;
                if (!TinyFruitSize(ctx, fr, out double tW, out double tH, out V3 tCol)) return false;   // плод уже заметен
                double g = M.Grow(age, fr.birth, fr.dur);
                if (g > fg) { fg = g; col = tCol; hasCol = true; }
                W = Math.Max(W, tW); H = Math.Max(H, tH);
            }
            double bud = M.Grow(age, o.birth, o.budDur), op = M.Grow(age, o.openStart, o.openDur);
            double wi = !double.IsInfinity(o.witherStart) ? M.Grow(age, o.witherStart, o.witherDur) : 0;
            bool closed = op < 0.35 || wi >= 0.9;
            double R = o.size * M.Smooth(bud) * (1 - 0.45 * wi) * (closed ? 0.3 : 1) + o.center * 0.5 * M.Smooth(bud);
            if (2 * R * pxm >= 3 || 2 * W * pxm >= 3) return false;
            if (fg < 0.3 || !hasCol) col = closed ? o.sepalCol : o.petal;
            W = Math.Max(W, R * 0.8); H = Math.Max(H, R * 1.6);
            return true;
        }
        // плод мельче полутора-двух пикселей: размеры для слияния в гроздь
        static bool TinyFruitSize(Ctx ctx, FruitOrgan o, out double W, out double H, out V3 col)
        {
            W = 0; H = 0; col = o.unripe;
            if (ctx.measure) return false;
            bool spike = o.grains > 1 || o.awn > 0;
            double g = M.Grow(ctx.age, o.birth, o.dur), R = o.size * Math.Pow(g, 0.9);
            W = spike ? R / (0.36 + 0.12 / Math.Max(1, o.grains)) : R;
            if (W * ctx.pxm >= (spike || o.point >= 0.25 ? 1.5 : 2)) return false;
            double rip = M.Grow(ctx.age, o.ripenStart, o.ripenDur);
            H = 2 * R * o.elong * (1 + (spike ? o.awn * M.Smooth(g * 1.2) * 0.5 : 0));
            col = M.MixC(o.unripe, o.ripe, M.Clamp01(rip * 1.15 - 0.08));
            return true;
        }

        // как рисовать пучок колючек на этом уровне: 2 — иглы, 1 — звёздочка, 0 — шейдером родителя
        static int SpineMode(Ctx ctx, SpinesOrgan o)
        {
            double lenPx = o.length * M.Smooth(M.Grow(ctx.age, o.birth, o.dur)) * ctx.pxm;
            return lenPx >= PX_needle ? 2 : lenPx >= PX_star ? 1 : 0;
        }
        // когда колючки слишком мелкие для карточек — тело кактуса рисует ареолы само
        static void AreoleParams(Ctx ctx, AxisOrgan o, double cur, out double off, out double spacing, out double size)
        {
            off = 0; spacing = 0; size = 0;
            var a = o.areoles;
            if (a == null || a.organ == null || ctx.age <= a.organ.birth || SpineMode(ctx, a.organ) != 0) return;
            spacing = Math.Max(1e-4, (a.to - a.from) * cur / a.count);
            double g = M.Smooth(M.Grow(ctx.age, a.organ.birth, a.organ.dur));
            off = a.from * cur + 0.25 * spacing;
            size = M.Clamp(a.organ.length / spacing * 0.25, 0.07, 0.2) * g;
        }

        // ---------- тень внутри кроны: «освещённость» места (0 — глубоко внутри, 1 — снаружи сверху) ----------
        static double Exposure(Ctx ctx, V3 p, V3 d)
        {
            double s = Math.Max(0.05, ctx.size);
            double radial = M.Smooth(M.Hypot(p.x, p.z) / (s * 0.38));
            double high = M.Smooth((p.y / s - 0.35) / 0.6);
            double up = d.y * 0.5 + 0.5;
            return M.Clamp01(0.42 * radial + 0.28 * high + 0.3 * up);
        }

        // ---------- облака листвы: мелкие листья копятся по ячейкам и рисуются карточками ----------
        static string CellKey(double x, double y, double z, double c) =>
            ((long)Math.Floor(x / c)).ToString(CultureInfo.InvariantCulture) + "," + ((long)Math.Floor(y / c)).ToString(CultureInfo.InvariantCulture) + "," + ((long)Math.Floor(z / c)).ToString(CultureInfo.InvariantCulture);
        static void AddFoliage(Ctx ctx, V3 p, double len, double area, V3 col, V3 light, double fb, int pi)
        {
            // ячейка — тоже решение: лист растущего растения не перескакивает в соседнее облако посреди перехода
            double c = ctx.cell;
            int cx = D(ctx, (int)Math.Floor(p.x / c)), cy = D(ctx, (int)Math.Floor(p.y / c)), cz = D(ctx, (int)Math.Floor(p.z / c));
            string key = cx.ToString(CultureInfo.InvariantCulture) + "," + cy.ToString(CultureInfo.InvariantCulture) + "," + cz.ToString(CultureInfo.InvariantCulture);
            if (ctx.leafAxis != null) key += "|" + ctx.leafAxis;
            if (!ctx.foliage.TryGetValue(key, out var e))
            {
                e = new Foliage { p = V3.Zero, n = 0, len = 0, area = 0, col = V3.Zero, light = V3.Zero, fb = 0, pi = pi, strand = ctx.leafAxis != null, surf = ctx.B.surf };
                ctx.foliage[key] = e; ctx.folKeys.Add(key);
            }
            e.p = e.p + p; e.n++; e.len += len; e.area += area; e.col = e.col + col; e.light = e.light + light; e.fb += fb;
            e.xx += p.x * p.x; e.xy += p.x * p.y; e.xz += p.x * p.z; e.yy += p.y * p.y; e.yz += p.y * p.z; e.zz += p.z * p.z;
        }
        // Облако повторяет то, как листья в ячейке лежат на самом деле: вытянуто вдоль главной оси их
        // разброса (плеть плюща даёт узкую вертикальную полосу, крона — круг) и не больше ячейки.
        static void EmitFoliage(Ctx ctx)
        {
            var B = ctx.B;
            foreach (string key in ctx.folKeys)
            {
                var e = ctx.foliage[key];
                double inv = 1.0 / e.n, len = e.len * inv;
                V3 m = e.p * inv;
                if (!e.strand)
                {
                    // обычная крона: круглое облако во всю ячейку — соседние облака смыкаются в сплошную массу
                    double R0 = Math.Max(ctx.cell * 0.7, len * 0.75);
                    double leaves0 = M.Clamp(M.JsRound(3 + e.n * 1.5), 4, 12);
                    double cover0 = Math.Min(1, e.area / (Math.PI * R0 * R0));
                    double ls0 = M.Clamp(Math.Max(len / (1.02 * R0), Math.Sqrt(cover0 * Math.PI / leaves0) / 0.51), 0.2, 2.18);
                    B.part = e.pi; B.NoSurface(); B.surf = e.surf;
                    Emit.Sprite(B, m, null, R0, R0, e.col * inv, Spr.FOLIAGE, leaves0 + (ls0 - 0.2) / 2,
                        e.light * inv, 0, (Hash.Str(key) % 997) / 997.0, e.fb * inv, 0.4);
                    continue;
                }
                // ковариация положений листьев
                double cxx = e.xx * inv - m.x * m.x, cxy = e.xy * inv - m.x * m.y, cxz = e.xz * inv - m.x * m.z;
                double cyy = e.yy * inv - m.y * m.y, cyz = e.yz * inv - m.y * m.z, czz = e.zz * inv - m.z * m.z;
                // главная ось — степенной итерацией
                V3 ax = new V3(0.3, 1, 0.2);
                for (int it = 0; it < 8; it++)
                {
                    var nx = new V3(cxx * ax.x + cxy * ax.y + cxz * ax.z, cxy * ax.x + cyy * ax.y + cyz * ax.z, cxz * ax.x + cyz * ax.y + czz * ax.z);
                    double l = M.Len(nx);
                    if (l < 1e-12) break;
                    ax = nx * (1 / l);
                }
                ax = M.Norm(ax, V3.Up);
                double trace = Math.Max(0, cxx + cyy + czz);
                double l1 = Math.Max(0, cxx * ax.x * ax.x + cyy * ax.y * ax.y + czz * ax.z * ax.z + 2 * (cxy * ax.x * ax.y + cxz * ax.x * ax.z + cyz * ax.y * ax.z));
                double lPerp = Math.Max(0, (trace - l1) * 0.5);
                double cap = ctx.cell * 0.75;
                double hH = M.Clamp(1.8 * Math.Sqrt(l1) + len * 0.6, len * 0.75, Math.Max(cap, len * 0.75));
                double hW = M.Clamp(1.8 * Math.Sqrt(lPerp) + len * 0.6, len * 0.75, Math.Max(cap, len * 0.75));
                hH = Math.Max(hH, hW);
                bool axial = D(ctx, hH > hW * 1.35);
                if (!axial) hW = hH = Math.Max(hH, hW);
                double R = Math.Sqrt(hW * hH);
                double leaves = M.Clamp(M.JsRound(3 + e.n * 1.5), 4, 12);
                // густота: настоящая площадь листьев в ячейке против площади карточки
                double cover = Math.Min(1, e.area / (Math.PI * hW * hH));
                double ls = M.Clamp(Math.Max(len / (1.02 * R), Math.Sqrt(cover * Math.PI / leaves) / 0.51), 0.2, 2.18);
                B.part = e.pi; B.NoSurface(); B.surf = e.surf;
                Emit.Sprite(B, m, axial ? ax : (V3?)null, hW, hH, e.col * inv, Spr.FOLIAGE + (axial ? Spr.AXIAL : 0), leaves + (ls - 0.2) / 2,
                    e.light * inv, 0, (Hash.Str(key) % 997) / 997.0, e.fb * inv, 0.4);
            }
        }

        // ---------- тонкая трубка по кривой: цветоножка, плодоножка ----------
        static void ThinTube(Ctx ctx, List<V3> cs, List<V3> ts, V3 n0, List<double> rads, V3 col, List<double> fx, double rnd, bool cap)
        {
            var B = ctx.B; double pxm = ctx.pxm, err = ctx.err;
            double rMaxPx = 0, rSum = 0, len = 0;
            for (int j = 0; j < cs.Count; j++) { rMaxPx = Math.Max(rMaxPx, rads[j] * pxm); rSum += rads[j]; if (j > 0) len += M.Len(cs[j] - cs[j - 1]); }
            if (ctx.measure) { for (int j = 0; j < cs.Count; j++) B.Grow(cs[j], rads[j]); return; }
            if (D(ctx, len * pxm < PX_thinLen)) return;
            var cols = new List<V3>(cs.Count); var arcs = new List<double> { 0 };
            for (int j = 0; j < cs.Count; j++) cols.Add(col);
            for (int j = 1; j < cs.Count; j++) arcs.Add(arcs[j - 1] + M.Len(cs[j] - cs[j - 1]));
            if (D(ctx, rSum / cs.Count * pxm < PX_thin)) { Emit.Ribbon(B, cs, ts, rads, cols, fx, arcs, rnd); return; }
            var ns = new List<V3>(); var bs = new List<V3>();
            V3 nn = n0;
            for (int j = 0; j < cs.Count; j++)
            {
                nn = M.Norm(nn - ts[j] * M.Dot(nn, ts[j]), M.Perp(ts[j]));
                ns.Add(nn); bs.Add(M.Cross(ts[j], nn));
            }
            B.Mat(Kind.SOLID, rnd);
            Emit.Tube(B, new TubeData { cs = cs, ts = ts, ns = ns, bs = bs, rads = rads, cols = cols, fx = fx, arcs = arcs },
                D(ctx, RingSegs(rMaxPx, err, 3, 8)), 0, 0, 0, cap ? Math.Max(rads[rads.Count - 1] * 0.7, 1e-7) : 0, cap ? 1 : 0);
        }
        // Черешок и главная жилка — одна трубка: начинается внутри стебля с утолщением,
        // идёт по черешку и уходит в лист по средней линии, сужаясь к нулю
        static void VeinTube(Ctx ctx, List<V3> cs, List<V3> ts, V3 n0, List<double> rads, List<V3> cols, List<double> fx, double rnd, int petioleN)
        {
            var B = ctx.B; double pxm = ctx.pxm, err = ctx.err;
            if (ctx.measure || cs.Count < 2) return;
            double rSum = 0, rMax = 0;
            for (int j = 0; j < cs.Count; j++) { rSum += rads[j]; rMax = Math.Max(rMax, rads[j]); }
            var arcs = new List<double> { 0 };
            for (int j = 1; j < cs.Count; j++) arcs.Add(arcs[j - 1] + M.Len(cs[j] - cs[j - 1]));
            if (D(ctx, rSum / cs.Count * pxm >= PX_vein))
            {
                var ns = new List<V3>(); var bs = new List<V3>();
                V3 nn = n0;
                for (int j = 0; j < cs.Count; j++)
                {
                    nn = M.Norm(nn - ts[j] * M.Dot(nn, ts[j]), M.Perp(ts[j]));
                    ns.Add(nn); bs.Add(M.Cross(ts[j], nn));
                }
                B.Mat(Kind.SOLID, rnd, new double[] { 0, 0, 0.15, 0 });
                Emit.Tube(B, new TubeData { cs = cs, ts = ts, ns = ns, bs = bs, rads = rads, cols = cols, fx = fx, arcs = arcs }, D(ctx, RingSegs(rMax * pxm, err, 3, 14)), 0, 0, 0, 0, 0);
                return;
            }
            // тонкая: только черешок лентой (жилку дорисует шейдер листа); тоньше ~0.8 px его за листом не видно
            int n = Math.Max(2, petioleN);
            if (D(ctx, arcs[n - 1] * pxm < PX_thinLen || rSum / cs.Count * pxm < 0.4)) return;
            Emit.Ribbon(B, cs, ts, rads, cols, fx, arcs, rnd, n);
        }
        // изогнутая кривая Эрмита, разбитая по пикселям
        static void HermiteCurve(Ctx ctx, V3 a, V3 ta, V3 b, V3 tb, int maxSegs, out List<V3> cs, out List<V3> ts)
        {
            double span = M.Len(b - a);
            int nSeg = ctx.measure ? 1 : D(ctx, ArcSegs(span * ctx.pxm, M.AngleBetween(M.Norm(ta), M.Norm(tb)), ctx.err, maxSegs));
            cs = new List<V3>(nSeg + 1); ts = new List<V3>(nSeg + 1);
            V3 tbn = M.Norm(tb);
            for (int k = 0; k <= nSeg; k++)
            {
                M.Hermite(a, ta, b, tb, (double)k / nSeg, out V3 p, out V3 t);
                cs.Add(p); ts.Add(M.Norm(t, tbn));
            }
        }

        // форма листа 0.7 так, как её увидит шейдер (после упаковки), с таблицей охвата — один раз на лист
        static LeafShape LeafShapeOf(LeafOrgan o)
        {
            var S = o.shape;
            if (S != null) return S;
            S = new LeafShape
            {
                A = o.shapeA, B = o.shapeB, acumen = LeafShape.Quant(o.acumen, 0, 1), asp = LeafShape.QuantAsp(o.width),
                heart = LeafShape.Quant(o.heart, 0, 1), hShape = LeafShape.Quant(o.hShape, 0, 1),
                hAng = LeafShape.Quant(o.hAng * 180 / Math.PI, 0, 100) * Math.PI / 180, sinus = LeafShape.Quant(o.sinus, 0, 1),
                palm = Math.Min(o.palm, 4), spread = LeafShape.Quant(o.palmSpread * 180 / Math.PI, 15, 150) * Math.PI / 180,
                pDepth = LeafShape.Quant(o.palmDepth, 0, 1), pLen = LeafShape.Quant(o.palmLen, 0.2, 1.2),
            };
            if (!S.Simple) S.Prepare();
            o.shape = S;
            return S;
        }

        // ---------- лист ----------
        static void BuildLeaf(Ctx ctx, LeafOrgan o, V3 nodeP, double stemR, V3 A, V3 O, double angle, double fxBase, double contR = 0)
        {
            double age = ctx.age, pxm = ctx.pxm, err = ctx.err;
            var B = ctx.B;
            double g = M.Grow(age, o.birth, o.dur);
            double total = o.length * Math.Pow(g, 0.85);
            if (D(ctx, total < 1e-4)) return;
            Begin(ctx, o, false);
            double phi = M.Lerp(0.2, angle + o.angJ, M.Smooth(g * 1.15));
            V3 start = contR > 0 ? nodeP : M.Madd(nodeP, O, stemR * 0.2);          // основание — внутри стебля (продолжение — на верхушке)
            V3 dir = M.Norm(A * Math.Cos(phi) + O * Math.Sin(phi));
            dir = M.Norm(KeepAbove(dir, start, total * 0.8, FLOOR + 0.004), dir);
            V3 side0 = M.Norm(M.Cross(A, O), M.Perp(dir));
            // у стены лист ложится вдоль неё лицом наружу: черешок уходит вбок от стебля в плоскости стены
            if (ctx.wall && start.z - ctx.wallZ < total * 0.8)
            {
                V3 Az = M.Norm(new V3(A.x, A.y, 0), V3.Up), sd = M.Norm(M.Cross(V3.Z, Az), V3.X);
                double sg = M.Dot(O, sd) + O.z >= 0 ? 1 : -1;
                V3 along = M.Norm(sd * (sg * Math.Sin(phi)) + Az * Math.Cos(phi), sd);
                dir = M.Norm(M.TurnBy(along, V3.Down, 0.3) * 0.93 + new V3(0, 0, 0.37));
                side0 = M.Norm(M.Cross(V3.Z, dir), side0);
            }
            side0 = M.Norm(side0 - dir * M.Dot(side0, dir), M.Perp(dir));
            double pl = total * o.petiole;
            double pr = Math.Min(o.petioleWidth, contR > 0 ? contR : stemR * 0.42) * Math.Sqrt(g);
            // черешок: выходит из стебля почти вдоль него и плавно отгибается к листу; с изгибом — дугой.
            // «Наклон пластины» — излом на конце черешка: пластина идёт под углом к нему
            V3 bladeStart = M.Madd(start, dir, stemR * 0.6), bdir = dir;
            double pBend = o.petioleBend * M.Smooth(g), gen = o.bladeAngle * M.Smooth(g);
            List<V3> petCs = null, petTs = null;
            if (D(ctx, pl > 1e-4 && pr > 1e-5))
            {
                double span = pl + stemR * 0.8;
                V3 dEnd = M.Rot(dir, side0, pBend), dCh = M.Rot(dir, side0, pBend * 0.5);
                double chord = Math.Abs(pBend) > 1e-3 ? span * Math.Sin(pBend / 2) / (pBend / 2) : span;
                V3 pEnd = M.Madd(start, dCh, chord);
                HermiteCurve(ctx, start, M.Norm(A * 0.55 + dir * 0.45) * span, pEnd, dEnd * span, 12, out petCs, out petTs);
                bladeStart = pEnd; bdir = dEnd;
            }
            if (gen != 0) bdir = M.Rot(bdir, side0, gen);
            double bl = Math.Max(1e-4, total - pl);
            double wid = bl * o.width * M.Lerp(0.35, 1, M.Smooth(g));
            if (ctx.measure) { B.Grow(start, pr * 2); B.Grow(bladeStart, wid); B.Grow(M.Madd(bladeStart, bdir, bl), wid * 1.6); return; }

            double lenPx = bl * pxm, widPx = wid * pxm;
            if (D(ctx, lenPx < PX_min)) return;
            double young = M.Clamp01((1 - g) * 0.8 + o.tint + o.youth);
            V3 baseCol = M.MixC(o.col, o.young, young);
            if (o.shade > 0) baseCol = M.ScaleC(baseCol, 1 - o.shade * 0.6 * (1 - Exposure(ctx, M.Madd(bladeStart, bdir, bl * 0.5), bdir)));
            void FxLeaf(double u, out double fb, out double ff) { fb = fxBase + (pl + u * bl) * o.sway * 0.3; ff = u * o.sway; }
            // мелкий лист (или веточка-карточка, чьи листочки уже мельче ~4 px) — в облако листвы
            if (D(ctx, lenPx < PX_leafCluster * ctx.cluster * (o.cluster > 1 ? 2.8 : 1)))
            {
                FxLeaf(0.5, out double fbh, out _);
                AddFoliage(ctx, M.Madd(bladeStart, bdir, bl * 0.5), bl, bl * wid * 1.3 * (o.cluster > 1 ? 0.8 : 1), baseCol, o.light, fbh, o.pi);
                return;
            }
            double round = M.Clamp((o.thickness - 0.06) / 0.14, 0, 1);
            double bend = o.droop * M.Smooth(g);
            double fold = M.Lerp(1.3, o.fold, M.Smooth(g * 1.1)) * (1 - round * 0.7);
            double curl = o.curl * M.Smooth(g);
            // веточка-карточка: шейдер рисует на ней o.cluster листочков
            if (o.cluster > 1)
            {
                Emit.BladeStrip(B, bladeStart, bdir, side0, new BladeOpts
                {
                    rows = D(ctx, ArcSegs(lenPx, Math.Abs(bend) + Math.Abs(o.twist * g) * 0.5, err * 2.5, 5)), cols = 2, full = true,
                    len = bl, wid = wid, bend = bend, bendPow = 1.4, lateral = o.lateral * g, twist = o.twist * g,
                    fx = FxLeaf, rnd = o.rnd, color = (u, v, under) => M.MixC(baseCol, o.light, (1 - u) * 0.1 + (under ? 0.3 : 0)),
                    sh = new[] { o.cluster + M.Clamp(o.widest, 0.15, 0.85), bl / Math.Max(wid, 1e-5), o.teethCode, 0.36 },
                    sh2 = new[] { o.shapeB, 6 + Math.Min(0.99, o.wave * 0.9), 0, o.veins },
                });
                return;
            }
            // форма 0.7 (кроме мясистых листьев: у них вблизи — линза старой формы): контур из лопастей, вырезы, отверстия
            bool v2 = round <= 0;
            LeafShape S = v2 ? LeafShapeOf(o) : null;
            int rows = ArcSegs(lenPx, Math.Abs(bend) + Math.Abs(o.lateral * g) + Math.Abs(o.twist * g) * 0.5, err, v2 ? 16 : 10);
            // волна края: крупной геометрией — только когда рядов хватает; мелкую рябь рисует шейдер
            double wave = o.wave * 0.6 * M.Smooth(g);
            if (wave * widPx > 6 && lenPx > 150) rows = Math.Max(rows, 6);
            // крупный лист вблизи: ряды чаще — изгиб и волна без граней
            if (v2 && lenPx > 220) rows = Math.Max(rows, Math.Min(18, (int)(lenPx / 55)));
            rows = D(ctx, rows);
            if (rows < 5) wave = 0;
            double tipA = o.tipAmount, edgeA = o.edgeTint;
            // vn — расстояние от жилки до края в долях полуширины (1 — край); у ленты считается по контуру
            // цвет вершины — среднее по её полосе вдоль листа: у дальнего уровня рядов мало, и цвет кончика,
            // взятый точкой на самом кончике, растекался бы на пол-листа (дальняя эхеверия становилась розовой)
            int colRows = 1000;
            V3 Tint(double u, double vn, bool under, double es = 1)
            {
                V3 c = M.MixC(baseCol, o.light, (1 - u) * 0.12);
                if (tipA > 0)
                {
                    double du = 0.5 / Math.Max(1, colRows), f = 0; int nf = 0;
                    for (int q = 0; q < 9; q++)
                    {
                        double x = u + du * (q * 0.25 - 1);
                        if (x < -1e-9 || x > 1 + 1e-9) continue;
                        f += M.Smooth((x - (1 - tipA)) / Math.Max(0.05, tipA)); nf++;
                    }
                    c = M.MixC(c, o.tipCol, nf > 0 ? f / nf : 0);
                }
                // кайма: цвет кончика по краю, шире и гуще к кончику
                if (edgeA > 0) c = M.MixC(c, o.tipCol, edgeA * es * M.Smooth((vn - (1 - 0.45 * edgeA)) / (0.45 * edgeA)) * (0.35 + 0.65 * M.Smooth(u)));
                return under ? M.MixC(c, o.light, 0.35) : c;
            }
            // у ленты цвет — в вершинах столбцов: при пяти столбцах кайма ложится у края, при трёх — слабее,
            // при двух (все вершины на краю) — только лёгким оттенком всего листа, иначе дальний лист целиком цвета каймы
            int edgeCols = 5;
            V3 Color(double u, double v, bool under)
            {
                if (edgeA <= 0 || edgeCols >= 5)
                    return Tint(u, edgeA > 0 ? Math.Abs(v) / Math.Max(0.05, Emit.BladeOutline(u, o.shapeA, o.shapeB, 0, 0, o.heart)) : 0, under);
                V3 c = Tint(u, 0, under);
                double w = edgeCols >= 3 ? (Math.Abs(v) > 0.5 ? 0.45 : 0) : 0.15;
                return M.MixC(c, o.tipCol, edgeA * w * (0.35 + 0.65 * M.Smooth(u)));
            }
            double thick = o.thickness * 2 * wid;
            if (D(ctx, round > 0.3 && thick * pxm > 3 && lenPx > 60))
            {
                // мясистый лист суккулента вблизи: замкнутая линза — объём без дыр
                // вблизи — гуще: мясистый лист рассматривают крупно, гранёный силуэт сразу бросается в глаза
                int lrows = D(ctx, (int)M.Clamp(RoundI(Math.Sqrt(lenPx) * 0.75), 4, 16)), lsegs = D(ctx, widPx > 160 ? 14 : widPx > 90 ? 12 : widPx > 40 ? 8 : 6);
                // кайма по вершинам сечения: при редком сечении крайние вершины занимают большую долю поверхности — кайма слабее
                double les = lsegs >= 12 ? 1 : lsegs >= 8 ? 0.55 : 0.25;
                colRows = lrows;
                Emit.Lens(B, bladeStart, bdir, side0, new LensOpts
                {
                    rows = lrows, segs = lsegs,
                    len = bl, wid = wid, thick = thick, A = o.shapeA, Bx = o.shapeB, heart = o.heart, bend = bend, bendPow = 1.6, twist = o.twist * g,
                    fold = Math.Max(0, fold) * 0.8, keel = 0.5, channel = 0.4, sharp = 0.6, gloss = 0.12, fx = FxLeaf, rnd = o.rnd, floor = LeafFloor,
                    color = (u, v, under) => M.MixC(Tint(u, Math.Abs(v), under, les), M.ScaleC(baseCol, 0.88), Math.Pow(Math.Abs(v), 4) * 0.25),
                });
                return;
            }
            // объём: вблизи пластина выгнута (края ниже жилки) — пять столбцов вершин; вдали — плоская лента
            const double dome = 0.16;
            double curlPx = (Math.Abs(curl) + wave * 0.5) * widPx;
            int cols = Math.Abs(fold) * widPx > 3 * err || curlPx > 3 * err || dome * widPx > 3 * err ? 3 : 2;
            if (widPx > 30 && (Math.Abs(curl) + Math.Abs(fold) * 0.5 + dome) * widPx > 7 * err) cols = 5;
            // крупный лист вблизи: столбцов больше — выгиб, загиб краёв и волна без граней (лопасти шире — ещё больше)
            if (v2 && cols == 5)
            {
                double wPx = widPx * (S.Simple ? 1 : Math.Max(1, S.YMax / Math.Max(S.asp, 1e-3) * 0.6));
                if (wPx > 110) cols = wPx > 420 ? 13 : wPx > 280 ? 11 : wPx > 180 ? 9 : 7;
            }
            cols = D(ctx, cols);
            edgeCols = cols; colRows = rows;
            double rnd10 = M.JsRound(M.Clamp(0.45 + Math.Abs(fold) * 0.4, 0, 1) * 10) + Math.Min(0.99, o.veins);
            var blade = Emit.BladeStrip(B, bladeStart, bdir, side0, new BladeOpts
            {
                rows = rows, cols = cols, len = bl, wid = wid, bend = bend, bendPow = 1.6, lateral = o.lateral * g, twist = o.twist * g, asym = o.asym,
                fold = fold, cup = -dome, curl = curl, wave = wave, waveFreq = 7, wavePhase = o.phase,
                fx = FxLeaf, color = Color, rnd = o.rnd, floor = LeafFloor,
                sh = new[] { o.shapeA, o.shapeB, o.teethCode, o.lobeCode },
                sh2 = v2 ? new[] { LeafShape.PackVeins(o.notch, o.veinCount, o.veinAngle * 180 / Math.PI, o.veinCurve), Math.Min(0.99, o.wave * 0.9), S.PackBase(), rnd10 }
                         : new[] { o.notch, Math.Min(0.99, o.wave * 0.9), o.heart, rnd10 },
                sh3 = v2 ? S.PackSh3(o.relief, o.splits, o.splitDepth, o.splitWidth, o.cutJitter, o.holes, o.holeSize, o.holePos, o.holeLen) : null,
                u0 = v2 ? S.u0 : 0, asp = v2 ? S.asp : 1,
                cover = v2 && !S.Simple ? (Func<double, double, double>)S.CoverRange : null,
            });
            // черешок + главная жилка одной трубкой (у узких листьев злаков жилку рисует только шейдер)
            if (petCs == null && o.width < 0.15) return;
            double rv = pr > 1e-5 ? pr : Math.Min(stemR * 0.3, wid * 0.09);
            if (v2) rv = Math.Max(rv, bl * 0.005 * Math.Sqrt(g));      // жилка видна и у листа без черешка — пластина не «висит»
            const double midLen = 0.72;
            var cs = new List<V3>(); var ts = new List<V3>(); var rads = new List<double>(); var cols2 = new List<V3>(); var fx = new List<double>();
            V3 vcol = M.MixC(o.col, o.light, 0.4);
            if (petCs != null)
            {
                for (int kk = 0; kk < petCs.Count; kk++)
                {
                    double t = (double)kk / (petCs.Count - 1);
                    cs.Add(petCs[kk]); ts.Add(petTs[kk]); rads.Add(contR > 0 ? M.Lerp(contR, rv, M.Smooth(t)) : rv * (1 + 0.85 * Math.Pow(1 - t, 3)));
                    cols2.Add(vcol); fx.Add(fxBase + t * pl * o.sway * 0.3);
                }
            }
            else { cs.Add(start); ts.Add(dir); rads.Add(contR > 0 ? Math.Max(contR, rv) : rv * 1.6); cols2.Add(vcol); fx.Add(fxBase); }
            int z0 = blade.zero, nb = blade.mids.Length - 1, ribN = cs.Count;
            for (int kk = z0 + 1; kk <= nb; kk++)
            {
                double u = blade.us[kk];
                if (u > midLen + 1e-6 && kk > z0 + 1) break;
                double t = Math.Min(1, u / midLen), rk = rv * M.Lerp(1, 0.12, Math.Pow(t, 0.8));
                if (D(ctx, rk * pxm < 0.9 && kk > z0 + 1)) break;        // дальше жилка тоньше пикселя — её дорисует шейдер
                // жилка утоплена в пластину: сверху — невысокий валик, снизу — выпуклая жилка (а не палочка поверх листа)
                double sink = v2 ? rk * 0.75 * M.Smooth(u / 0.08) : 0;
                cs.Add(M.Madd(blade.mids[kk], blade.Ns[kk], -sink)); ts.Add(blade.tans[kk]); rads.Add(rk);
                cols2.Add(M.MixC(vcol, baseCol, t * 0.6));
                FxLeaf(u, out double fbu, out _);
                fx.Add(fbu);
                if (u <= 0.2) ribN = cs.Count;                      // тонкий черешок лентой заходит в основание пластины — без щели
            }
            VeinTube(ctx, cs, ts, blade.Ns[z0], rads, cols2, fx, o.rnd, ribN);
        }

        // ---------- цветок ----------
        static void BuildFlower(Ctx ctx, FlowerOrgan o, V3 bse, V3 dir, double rTip, double fxBase, bool hasSurf, V3 surfN)
        {
            double age = ctx.age, pxm = ctx.pxm, err = ctx.err;
            var B = ctx.B;
            if (!D(ctx, age > o.birth)) return;
            Begin(ctx, o, false);
            double bud = M.Grow(age, o.birth, o.budDur);
            double op = M.Grow(age, o.openStart, o.openDur);
            double wi = !double.IsInfinity(o.witherStart) ? M.Grow(age, o.witherStart, o.witherDur) : 0;
            // когда наливается плод, головка цветка клонится под его весом
            double fg = 0, hang = 0;
            foreach (var kd in o.kids)
                if (age > kd.o.birth)
                {
                    var fo = kd.o as FruitOrgan;
                    fg = Math.Max(fg, M.Grow(age, kd.o.birth, fo != null ? fo.dur : 0));
                    hang = Math.Max(hang, fo != null ? fo.hang : 0);
                }
            V3 A = fg > 0 ? M.TurnToward(dir, V3.Down, hang * M.Smooth(fg) * 0.85) : dir;
            if (hasSurf) A = KeepOut(A, surfN, 0.35);
            V3 c = bse; double rT = rTip, fxF = fxBase;
            // цветоножка: тонкий стебелёк, на котором голова поворачивается
            double stalk = o.stalk * M.Smooth(bud * 1.6);
            if (D(ctx, stalk > 1e-4))
            {
                double sr = Math.Max(0.0007, Math.Min(rTip * 0.8, o.size * 0.05 + 0.0008)) * M.Lerp(0.5, 1, M.Smooth(bud));
                V3 end = M.Madd(bse, dir, stalk * 0.62) + A * (stalk * 0.4);
                HermiteCurve(ctx, bse, dir * stalk, end, A * stalk, 5, out var cs, out var ts);
                var fx = new List<double>(); var rr = new List<double>();
                for (int k = 0; k < cs.Count; k++)
                {
                    fx.Add(fxBase + (double)k / (cs.Count - 1) * stalk * o.sway * 2);
                    rr.Add(sr * (1 + 0.25 * k / (cs.Count - 1)));
                }
                ThinTube(ctx, cs, ts, M.Perp(dir), rr, o.sepalCol, fx, o.rnd, false);
                c = end; rT = sr * 1.25; fxF = fx[fx.Count - 1];
            }
            V3 nR = M.Perp(A), bR = M.Cross(A, nR);
            double S = o.size;
            double recR = M.Lerp(rT, o.center * M.Lerp(0.8, 1, op) + rT * 0.3, M.Smooth(bud));
            double recH = (0.07 * (S / 0.36) + 0.004) * M.Smooth(bud);
            double tubeH = S * o.tube * M.Smooth(bud);                 // трубка цветка (у кактуса — с чешуйками)
            V3 c0 = M.Madd(c, A, recH + tubeH);
            void KidsFruit()
            {
                foreach (var kd in o.kids)
                {
                    if (!(kd.o is FruitOrgan fr) || !D(ctx, age > kd.o.birth)) continue;
                    V3 Ok = M.AzDir(nR, bR, kd.az);
                    BuildFruit(ctx, fr, c0, M.Rot(A, M.Norm(M.Cross(A, Ok), M.Perp(A)), kd.angle), fxF);
                }
                Begin(ctx, o, false);                 // дальше снова рисуется сам цветок
            }
            if (ctx.measure) { B.Grow(c0, S * 1.1 * M.Smooth(bud) + recR); KidsFruit(); return; }

            // мелкая головка — одна карточка с рисунком цветка (или бутона)
            double headR = S * M.Smooth(bud) * (1 - 0.45 * wi) + recR + tubeH * 0.3;
            double headPx = headR * 2 * pxm;
            // у многолепестковой корзинки мелкие детали теряются раньше — карточка включается на большем размере
            if (D(ctx, headPx < PX_flowerCard * (1 + Math.Max(0, o.petals.Count - 6) / 16.0)))
            {
                if (D(ctx, headPx > PX_min * 2))
                {
                    if (D(ctx, op < 0.35 || wi >= 0.9))
                    {
                        // бутон или облетевший цветок — шарик цвета чашечки
                        double rb = Math.Max(recR, S * M.Smooth(bud) * 0.28) * (wi >= 0.9 ? 0.7 : 1);
                        Emit.Sprite(B, M.Madd(c, A, rb), A, rb * 0.8, rb, M.MixC(o.sepalCol, o.petal, op * 0.6), Spr.BERRY + Spr.AXIAL, 0, o.sepalCol, 0, o.rnd, fxF, 0);
                    }
                    else
                    {
                        double R = S * M.Smooth(bud) * Math.Max(0.45, Math.Sin(Math.Min(1.5, M.Lerp(0.1, o.open, M.Smooth(op))))) * (1 - 0.45 * wi) + recR * 0.5;
                        V3 pc = wi > 0 ? M.MixC(o.petal, WITHERED, wi * 0.6) : o.petal;
                        // ширина лепестка в долях сектора между соседними лепестками
                        int np = Math.Max(3, o.petals.Count);
                        double wd = Math.Atan(o.width / 0.65) / (Math.PI / np);
                        Emit.Sprite(B, M.Madd(c0, A, S * 0.04), A, R, R, pc, Spr.FLOWER + Spr.DISK, np + M.Clamp(wd / 1.5, 0.05, 0.99),
                            o.centerCol, M.Clamp(o.center / Math.Max(R, 1e-5), 0.12, 0.6), o.rnd, fxF, 0);
                    }
                }
                KidsFruit();
                return;
            }

            // цветоложе
            double recPx = recR * pxm;
            if (D(ctx, tubeH > 1e-5))
            {
                // трубка: плавная «ваза» от стебля к цветку, чешуйки черепицей рисует шейдер
                double tR = Math.Max(recR * 0.62, rT * 1.15), T = tubeH;
                var prof = new[]
                {
                    new[] { rT * 1.05, 0 }, new[] { M.Lerp(rT, tR, 0.7), T * 0.22 }, new[] { tR, T * 0.55 }, new[] { tR * 1.05, T * 0.85 },
                    new[] { recR * 0.85, T + recH * 0.7 }, new[] { recR * 0.9, T + recH }, new[] { recR * 0.5, T + recH * 1.08 }, new[] { 0, T + recH * 1.1 },
                };
                B.Mat(Kind.SOLID, o.rnd, new double[] { -2, 0, 0.1, 0 });
                Emit.Lathe(B, c, A, nR, bR, D(ctx, recPx > 6) ? prof : new[] { prof[0], prof[2], prof[4], prof[7] }, D(ctx, RingSegs(recPx, err, 5, 14)),
                    t => M.MixC(o.sepalCol, o.petalBase, M.Smooth(t * 1.2) * 0.75), fxF);
            }
            else if (D(ctx, fg < 0.3))
            {
                // цветоложе (когда наливается плод, его закрывает плод — не рисуем)
                B.Mat(Kind.SOLID, o.rnd);
                Emit.Lathe(B, c, A, nR, bR, D(ctx, recPx > 10)
                    ? new[] { new[] { rT, 0 }, new[] { M.Lerp(rT, recR * 0.6, 0.5), recH * 0.35 }, new[] { recR * 0.85, recH * 0.8 }, new[] { recR * 0.9, recH }, new[] { recR * 0.5, recH * 1.08 }, new[] { 0, recH * 1.1 } }
                    : new[] { new[] { rT, 0 }, new[] { recR * 0.85, recH * 0.8 }, new[] { recR * 0.55, recH * 1.06 }, new[] { 0, recH * 1.1 } },
                    D(ctx, RingSegs(recPx, err, 4, 14)), _ => o.sepalCol, fxF);
            }
            if (D(ctx, bud <= 0)) return;

            // чашелистики
            foreach (var sp in o.sepals)
            {
                V3 O = M.AzDir(nR, bR, sp.az);
                double phi = M.Lerp(0.25, 1.85 + sp.angJ, M.Smooth(op * 1.2));
                V3 d = M.Norm(A * Math.Cos(phi) + O * Math.Sin(phi));
                if (hasSurf) d = KeepOut(d, surfN, 0.1);
                double len = S * o.sepalSize * sp.lenS * M.Smooth(bud);
                if (D(ctx, len * pxm < 1.5)) continue;
                double bend = M.Lerp(-0.2, 0.3, op);
                Emit.BladeStrip(B, M.Madd(M.Madd(c0, O, recR * 0.75), A, -recH * 0.3 - tubeH * 0.08), d, M.Norm(M.Cross(A, O)), new BladeOpts
                {
                    rows = D(ctx, ArcSegs(len * pxm, Math.Abs(bend), err, 4)), cols = D(ctx, len * 0.42 * pxm > 14 ? 3 : 2),
                    len = len, wid = len * 0.42, bend = bend, bendPow = 1.5, fold = 0.15, cup = 0.3, twist = sp.twist * op,
                    fx = (double u, out double fb, out double ff) => { fb = fxF; ff = u * o.sway * 0.4; }, rnd = o.rnd,
                    color = (u, v, under) => M.MixC(M.ScaleC(o.sepalCol, 0.9), o.sepalCol, u),
                    sh = new[] { Math.Log(0.5) / Math.Log(0.45), 1.4, 0, 0 }, sh2 = new double[] { 0, 2, 0, 4 },
                });
            }

            // лепестки
            if (D(ctx, wi < 1))
            {
                double fall = 1 - M.Smooth((wi - 0.55) / 0.45);
                double fringe = o.fringe > 0 ? M.JsRound(6 + 10 * o.width) + Math.Min(0.99, o.fringe) : 0;
                foreach (var pt in o.petals)
                {
                    double oo = M.Grow(age, pt.open, o.openDur);
                    double lenP = S * pt.lenS * M.Smooth(bud) * M.Lerp(0.62, 1, oo) * (1 - 0.45 * wi) * fall;
                    double lenPx = lenP * pxm;
                    if (D(ctx, lenPx < 1.2)) continue;
                    double phi = M.Lerp(0.1, o.open * (pt.layer != 0 ? Math.Pow(0.8, pt.layer) : 1) + pt.angJ, M.Smooth(oo)) + wi * 0.8;
                    V3 O = M.AzDir(nR, bR, pt.az);
                    V3 d = M.Norm(A * Math.Cos(phi) + O * Math.Sin(phi));
                    if (hasSurf) d = KeepOut(d, surfN, 0.12);
                    double tint = (1 - oo) * 0.5;
                    double bend = M.Lerp(-0.45, o.curl, oo) + wi * 0.5;
                    double widPx = lenP * o.width * pxm, cup = M.Lerp(1.0, o.cup, oo);
                    int rows = D(ctx, ArcSegs(lenPx, Math.Abs(bend) + Math.Abs(pt.lateral * oo) + Math.Abs(pt.twist * oo) * 0.5, err, 8));
                    // объём: желобок по середине и выгнутое сечение — вблизи пятью столбцами вершин
                    const double crease = 0.08;
                    int pcols = D(ctx, (cup + crease) * widPx > 2.5 * err && widPx > 8 ? (widPx > 40 ? 5 : 3) : 2);
                    double wiL = wi;
                    Emit.BladeStrip(B, M.Madd(M.Madd(c0, O, recR * 0.45), A, pt.layer * 0.01 * (S / 0.36)), d, M.Norm(M.Cross(A, O)), new BladeOpts
                    {
                        rows = pcols == 5 ? Math.Max(rows, 3) : rows, cols = pcols,
                        len = lenP, wid = lenP * o.width, bend = bend, bendPow = 1.4,
                        lateral = pt.lateral * oo, twist = pt.twist * oo, asym = pt.asym,
                        fold = crease, cup = cup, curl = 0, wave = rows >= 5 ? o.ruffle * 0.2 * oo : 0, waveFreq = 9, wavePhase = pt.phase,
                        fx = (double u, out double fb, out double ff) => { fb = fxF; ff = u * o.sway * 0.6; }, rnd = o.rnd,
                        color = (u, v, under) =>
                        {
                            V3 col = M.MixC(o.petalBase, o.petal, M.Smooth(u * 2.2));
                            col = M.MixC(col, o.petalTip, M.Smooth((u - 0.45) * 2));
                            col = M.MixC(col, o.sepalCol, tint * (1 - u * 0.6));
                            return wiL > 0 ? M.MixC(col, WITHERED, wiL * 0.6) : col;
                        },
                        sh = new[] { o.shapeA, o.shapeB, fringe, 0 }, sh2 = new[] { o.notch, 2 + Math.Min(0.99, o.ruffle), 0, 5 + Math.Min(0.99, o.veins) },
                    });
                }
            }

            // серединка (пока не начал наливаться плод)
            double cr = o.center * M.Smooth(op) * (1 - 0.5 * wi) * (1 - M.Smooth(fg * 3));
            if (D(ctx, cr * pxm > PX_min))
            {
                int K = D(ctx, (int)M.Clamp(RoundI(Math.Sqrt(cr * pxm / 2)), 2, 5));
                var prof = new double[K + 1][];
                for (int q = 0; q <= K; q++) { double a = (double)q / K * Math.PI / 2; prof[q] = new[] { cr * Math.Cos(a), cr * o.centerHeight * Math.Sin(a) }; }
                V3 light = M.MixC(o.centerCol, new V3(1, 0.97, 0.9), 0.25);
                B.Mat(Kind.SOLID, o.rnd, new double[] { -1, 0, 0.15, 0 });           // -1: шейдер рисует цветочки серединки бугорками
                Emit.Lathe(B, M.Madd(c0, A, -cr * 0.05), A, nR, bR, prof, D(ctx, RingSegs(cr * pxm, err, 4, 14)), t => M.MixC(o.centerCol, light, t * 0.8), fxF);
            }
            KidsFruit();
        }

        // ---------- плод, ягода, зерно, колосок ----------
        static void BuildFruit(Ctx ctx, FruitOrgan o, V3 bse, V3 dir, double fxBase)
        {
            double age = ctx.age, pxm = ctx.pxm, err = ctx.err;
            var B = ctx.B;
            double g = M.Grow(age, o.birth, o.dur);
            double R = o.size * Math.Pow(g, 0.9);
            if (D(ctx, R < 1e-4)) return;
            Begin(ctx, o, true);
            double rip = M.Grow(age, o.ripenStart, o.ripenDur);
            V3 F = M.TurnToward(dir, V3.Down, o.hang * M.Smooth(g));
            F = M.Rot(F, M.Perp(F), o.tilt * g);
            double fxF = fxBase + o.stalk * o.sway * 2;
            V3 top = bse;
            double sl = o.stalk * M.Smooth(g * 2);
            if (D(ctx, sl > 1e-4 && (ctx.measure || sl * pxm >= 8)))
            {
                V3 end = M.Madd(bse, F, sl);
                HermiteCurve(ctx, bse, dir * sl, end, F * sl, 3, out var cs, out var ts);
                double sr = Math.Max(0.0012, R * 0.07);
                var rr = new List<double>(); var fx = new List<double>();
                for (int k = 0; k < cs.Count; k++)
                {
                    rr.Add(sr * (1.1 - 0.2 * k / (cs.Count - 1)));
                    fx.Add(M.Lerp(fxBase, fxF, (double)k / (cs.Count - 1)));
                }
                ThinTube(ctx, cs, ts, M.Perp(dir), rr, o.stalkCol, fx, o.rnd, false);
                top = end;
            }
            V3 col = o.RipeColor(rip * 1.15 - 0.08);
            bool spike = o.grains > 1 || o.awn > 0;
            if (ctx.measure)
            {
                double H0 = spike ? 2 * R * o.elong * (1 + o.awn) : 2 * R * o.elong;
                B.Grow(M.Madd(top, F, H0 / 2), Math.Max(R * 1.5, H0 / 2));
                return;
            }
            // колосок: зёрна веером и ости — одна карточка, которая поворачивается к камере вокруг своей оси
            if (spike)
            {
                int nG = Math.Max(1, o.grains);
                double gl = 2 * R * o.elong, awnL = o.awn * gl * M.Smooth(g * 1.2);
                double H = gl + awnL, halfW = R / (0.36 + 0.12 / nG);
                if (D(ctx, Math.Max(halfW, H / 2) * pxm < PX_min)) return;
                Emit.Sprite(B, M.Madd(top, F, H / 2), F, halfW, H / 2, col, Spr.GRAIN + Spr.AXIAL, nG + Math.Min(0.9, awnL / H), o.awnCol, 0, o.rnd, fxF, 0);
                return;
            }
            double Rpx = R * pxm;
            if (D(ctx, Rpx < PX_min)) return;
            V3 nF = M.Perp(F), bF = M.Cross(F, nF);
            // плод без острого носика — эллипсоид-импостер: 2 треугольника при любом размере
            if (o.point < 0.25)
            {
                double H = R * o.elong;
                double lobes = o.lobes > 0 && Rpx * o.lobeDepth > 0.5 ? o.lobes + M.Clamp(o.lobeDepth, 0.01, 0.99) : 0;
                Emit.Impostor(B, M.Madd(top, F, H), F, R * o.squash, H,
                    o.RipeColor(rip * 1.15 - 0.15), o.RipeColor(rip * 1.15),
                    lobes, o.dent, o.gloss, o.rnd, fxF, 0);
                Calyx(ctx, o, top, F, nF, bF, R, g, fxF);
                return;
            }
            // мелкий заострённый плод — карточка
            if (D(ctx, Rpx < PX_fruitSprite))
            {
                double hh = R * o.elong;
                Emit.Sprite(B, M.Madd(top, F, hh), F, R * o.squash, hh, col, Spr.BERRY + Spr.AXIAL, 0, M.ScaleC(col, 1.2), o.gloss, o.rnd, fxF, 0);
                return;
            }
            // тело плода: вращение профиля с долями; детализация — по размеру на экране
            int ring = D(ctx, RingSegs(Rpx, err, 5, 20));
            int rows = (int)M.Clamp(Math.Ceiling(ring / 2.0), 3, 10) + 1;
            int segsN = ring;
            if (o.lobes > 0 && Rpx * o.lobeDepth > err) segsN = Math.Max(segsN, o.lobes * (Rpx * o.lobeDepth > 6 ? 4 : 2));
            segsN = D(ctx, segsN);
            var G = new V3[rows * segsN]; var centers = new V3[rows]; var poleN = new V3[rows]; var lobeF = new double[rows * segsN];
            V3 mid = M.Madd(top, F, R * o.elong);
            for (int r = 0; r < rows; r++)
            {
                double th = (double)r / (rows - 1) * Math.PI, st = Math.Sin(th), ct = Math.Cos(th);
                double h = R * o.elong * (1 - ct);
                double rr = R * st * o.squash;
                h += o.dent * R * 0.32 * (1 - M.Smooth(th / 0.9));
                if (o.point != 0) { double pt = M.Smooth((th - 1.4) / 1.6); rr *= 1 - o.point * 0.55 * pt; h += o.point * R * 0.6 * pt * pt; }
                V3 cc = M.Madd(top, F, h);
                centers[r] = mid;
                poleN[r] = r == 0 ? -F : F;
                for (int s = 0; s < segsN; s++)
                {
                    double ph = (double)s / segsN * M.TAU;
                    double lf = o.lobes != 0 ? 1 - Math.Pow(Math.Abs(Math.Cos(o.lobes * ph / 2 + o.lobePhase)), 0.6) : 0;
                    lobeF[r * segsN + s] = lf;
                    G[r * segsN + s] = M.Madd(cc, nF * Math.Cos(ph) + bF * Math.Sin(ph), rr * (1 - o.lobeDepth * lf * Math.Pow(st, 0.6)));
                }
            }
            B.Mat(Kind.SOLID, o.rnd, new[] { 0, 0, o.gloss, 0 });
            Emit.Revolve(B, G, rows, segsN, centers, poleN, (r, s) =>
            {
                double tpos = (double)r / (rows - 1);
                V3 cl = o.RipeColor(rip * 1.15 - (1 - tpos) * 0.15);
                return M.ScaleC(cl, 1 - 0.1 * lobeF[r * segsN + s] * o.lobeDepth * 3);
            }, fxF, 0);
            Calyx(ctx, o, top, F, nF, bF, R, g, fxF);
        }
        // чашечка сверху — звёздочка из узких чашелистиков
        static void Calyx(Ctx ctx, FruitOrgan o, V3 top, V3 F, V3 nF, V3 bF, double R, double g, double fxF)
        {
            if (!(o.calyx > 0 && o.calyxSize > 0)) return;
            var B = ctx.B; double pxm = ctx.pxm, err = ctx.err;
            V3 up = -F;
            for (int i = 0; i < o.calyx; i++)
            {
                V3 O = M.AzDir(nF, bF, o.calyxRot + (double)i / o.calyx * M.TAU);
                V3 d = M.Rot(up, M.Norm(M.Cross(up, O), M.Perp(up)), 1.65);
                double len = R * o.calyxSize * 1.2 * M.Smooth(g * 1.5);
                if (D(ctx, len * pxm < 1.5)) continue;
                Emit.BladeStrip(B, M.Madd(top, F, R * 0.04), d, M.Norm(M.Cross(up, O)), new BladeOpts
                {
                    rows = D(ctx, ArcSegs(len * pxm, 0.9, err, 3)), cols = 2, len = len, wid = len * 0.3, bend = 0.75, bendPow = 1.3, fold = 0.1,
                    fx = (double u, out double fb, out double ff) => { fb = fxF; ff = 0; }, rnd = o.rnd,
                    color = (u, v, under) => M.MixC(M.ScaleC(o.stalkCol, 0.85), o.stalkCol, u),
                    sh = new[] { Math.Log(0.5) / Math.Log(0.3), 1.5, 0, 0 }, sh2 = new double[] { 0, 0, 0, 0.3 },
                });
            }
        }

        // ---------- колючки ----------
        static void BuildSpines(Ctx ctx, SpinesOrgan o, V3 surfP, V3 N, V3 A, double fxBase)
        {
            var B = ctx.B;
            double g = M.Grow(ctx.age, o.birth, o.dur);
            if (D(ctx, g <= 0)) return;
            Begin(ctx, o, false);
            double sg = M.Smooth(g);
            if (ctx.measure) { B.Grow(surfP, o.length * sg * 1.25); return; }
            int mode = D(ctx, SpineMode(ctx, o));
            if (mode == 0) return;
            V3 T1 = M.Norm(A - N * M.Dot(A, N), M.Perp(N)), T2 = M.Cross(N, T1);
            double ra = (o.length * 0.12 + 0.002) * o.areole * sg;
            if (mode == 2)
            {
                // опушка — диск на карточке; каждая игла — узкая карточка вдоль себя
                if (D(ctx, ra > 1e-4)) Emit.Sprite(B, M.Madd(surfP, N, ra * 0.3), N, ra, ra, o.areoleCol, Spr.STAR + Spr.DISK, 0, o.areoleCol, 0.95, o.rnd, fxBase, 0);
                foreach (var sp in o.spines)
                {
                    double st = Math.Sin(sp.theta), ct = Math.Cos(sp.theta);
                    V3 d = M.Norm(N * ct + (T1 * Math.Cos(sp.phi) + T2 * Math.Sin(sp.phi)) * st);
                    double len = o.length * sp.lenS * sg;
                    Emit.Sprite(B, M.Madd(surfP, d, len / 2), d, o.thick * Math.Max(0.4, sg), len / 2, o.col, Spr.NEEDLE + Spr.AXIAL, 0, o.tipCol, 0, o.rnd, fxBase, 0);
                }
                return;
            }
            // звёздочка: все боковые иглы и опушка — на одной карточке поверх тела
            double spread = 0; Spine central = null;
            foreach (var sp in o.spines) { if (sp.theta < 0.3) central = sp; else spread = Math.Max(spread, sp.theta); }
            double Rs = o.length * sg * Math.Max(0.45, Math.Sin(spread != 0 ? spread : 0.7)) * 1.05;
            int radial = o.spines.Count - (central != null ? 1 : 0);
            Emit.Sprite(B, M.Madd(surfP, N, o.length * sg * 0.12), N, Rs, Rs, o.col, Spr.STAR + Spr.DISK, Math.Max(1, radial), o.tipCol,
                ra > 0 ? M.Clamp(ra / Rs, 0.08, 0.35) : 0, o.rnd, fxBase, 0);
            if (central != null && D(ctx, o.length * central.lenS * sg * ctx.pxm >= PX_star * 1.6))
            {
                double len = o.length * central.lenS * sg;
                V3 d = M.Norm(N * Math.Cos(central.theta) + T1 * Math.Sin(central.theta));
                Emit.Sprite(B, M.Madd(surfP, d, len / 2), d, o.thick * 0.8, len / 2, o.col, Spr.NEEDLE + Spr.AXIAL, 0, o.tipCol, 0, o.rnd, fxBase, 0);
            }
        }
    }
}
