// ============================================================================
//  Plant Forge · компиляция: вид + зерно → конкретное растение (перенос compile.js)
//
//  Здесь решается всё, что зависит от случая: сколько органов, где они сидят,
//  когда появятся (в днях), какого размера. Геометрии нет — её строит Build
//  под любой возраст. Одно и то же зерно всегда даёт то же растение, а
//  случайность каждого органа и параметра независима.
// ============================================================================
using System;
using System.Collections.Generic;

namespace PlantForge
{
    public enum OrganKind { Axis, Leaf, Flower, Fruit, Spines }

    public abstract class Organ
    {
        public OrganKind kind;
        public Part part;
        public int pi;                 // номер части (для подсветки и разбора треугольников)
        public double birth, end, rnd;
        // поверхность органа (группа «Поверхность»): блеск, чёткость блика, мягкость, бархат, разброс цвета, тень в кроне
        public double gloss, sharp = 0.5, soft, sheen, colorVar, shade;
        public List<Kid> kids;         // есть у осей и цветков
        /// <summary>Длительность для утолщения узла (как «dur || budDur || 0.5» в эталоне).</summary>
        public abstract double SwellDur { get; }
    }

    public sealed class Kid
    {
        public Organ o;
        public int seg;
        public double frac, az, angle;
        public bool center;
    }

    public sealed class Seg { public double len, birth, dur, wobA, wobAng; }

    public sealed class Areoles { public double from, to, count; public SpinesOrgan organ; }

    public sealed class AxisOrgan : Organ
    {
        public uint seed;
        public bool isRoot;
        public int n;
        public Seg[] segs;
        public double[] cum;
        public double finalLen, radius, tip, ribDepth, ribPhase, cap, flare, swell, curvature, bendAz, gravity, nod;
        public double point, smoothJoin;
        public List<double[]> profile;
        public int ribs;
        public V3 colBase, col, colYoung;
        public double sway, pipe, sag, coil, helix, bark, climb;
        public Areoles areoles;
        public override double SwellDur => 0.5;
    }

    public sealed class LeafOrgan : Organ
    {
        public double dur, length, width, shapeA, shapeB, petiole, petioleWidth, thickness, fold, droop, curl, wave,
            twist, lateral, asym, angJ, phase, sway, tipAmount, tint, teethCode, lobeCode, notch, heart, veins,
            widest, pointy, edgeTint, youth;
        public int cluster;
        // форма 0.7: кончик, ушки, пальчатые лопасти, вырезы, отверстия, жилки, излом черешка
        public double acumen, hShape, hAng, sinus, palmSpread, palmDepth, palmLen, splitDepth, splitWidth, holeSize, holePos, holeLen,
            cutJitter, veinAngle, veinCurve, relief, petioleBend, bladeAngle;
        public int palm, splits, holes, veinCount;
        public LeafShape shape;   // форма 0.7 с таблицей охвата — один раз на лист (см. Build.LeafShapeOf)
        public V3 col, light, young, tipCol;
        public override double SwellDur => dur != 0 ? dur : 0.5;
    }

    public sealed class Petal { public double az, lenS, angJ, twist, lateral, asym, open, phase; public int layer; }
    public sealed class Sepal { public double az, lenS, angJ, twist; }

    public sealed class FlowerOrgan : Organ
    {
        public uint seed;
        public double budDur, openStart, openDur, size, width, shapeA, shapeB, open, cup, curl, ruffle, center, centerHeight,
            sepalSize, sway, phase, stalk, notch, fringe, veins, tube, witherStart, witherDur;
        public V3 petalBase, petal, petalTip, centerCol, sepalCol;
        public double pos;            // положение цветка на оси — его наследуют плоды (кривые параметров плода)
        public List<Petal> petals = new List<Petal>();
        public List<Sepal> sepals = new List<Sepal>();
        public override double SwellDur => budDur != 0 ? budDur : 0.5;
    }

    public sealed class FruitOrgan : Organ
    {
        public double dur, ripenStart, ripenDur, size, elong, lobeDepth, point, dent, stalk, hang, calyxSize, sway,
            lobePhase, squash, tilt, calyxRot, awn, turn;
        public int lobes, calyx, grains;
        public V3 unripe, ripe, stalkCol, awnCol, turnCol;
        /// <summary>Цвет созревания t (0 — незрелый, 1 — спелый): прямо или через промежуточный цвет.</summary>
        public V3 RipeColor(double t)
        {
            t = M.Clamp01(t);
            if (turn <= 0) return M.MixC(unripe, ripe, t);
            V3 mid = M.MixC(M.MixC(unripe, ripe, 0.5), turnCol, turn);
            return t < 0.5 ? M.MixC(unripe, mid, M.Smooth(t * 2)) : M.MixC(mid, ripe, M.Smooth(t * 2 - 1));
        }
        public override double SwellDur => dur != 0 ? dur : 0.5;
    }

    public sealed class Spine { public double theta, phi, lenS; }

    public sealed class SpinesOrgan : Organ
    {
        public double dur, length, thick, areole;
        public List<Spine> spines = new List<Spine>();
        public V3 col, tipCol, areoleCol;
        public override double SwellDur => dur != 0 ? dur : 0.5;
    }

    /// <summary>Конкретное растение: что, где и когда вырастет.</summary>
    public sealed class PlantInstance
    {
        public Species species;
        public uint seed;
        public AxisOrgan root;
        public double days;
        public Dictionary<string, int> partIndex;
        public int organs;
        public bool overflow;
    }

    public static class Compiler
    {
        public const int MAX_ORGANS = 6000;

        sealed class Ctx
        {
            public bool linear;
            public int count;
            public bool overflow;
            public Dictionary<string, int> partIndex = new Dictionary<string, int>();
            public V3 Conv(object h) { var c = M.HexToRgb(h as string); return linear ? M.SrgbToLinear(c) : c; }
        }

        static double EdgeCode(double n, double d) => n > 0 ? n + M.Clamp(d, 0.01, 0.99) : 0;

        /// <summary>Читатель параметров одного органа: база × кривая(pos) ± разброс.</summary>
        sealed class Reader
        {
            readonly Part part; readonly uint seed; readonly double pos;
            public Reader(Part part, uint seed, double pos) { this.part = part; this.seed = seed; this.pos = pos; }
            public object Raw(string key) => Schema.RawParam(part, key);
            public double N(string key)
            {
                var def = Schema.FindDef(part.type, key);
                object raw = Schema.RawParam(part, key);
                if (def == null) return Schema.AsNum(raw);
                if (def.type == "color" || def.type == "enum" || def.type == "bool" || def.type == "curve") return Schema.AsNum(raw);
                object v = raw; double vr = 0; List<double[]> cv = null;
                if (raw is JObj o) { v = o.Get("v"); vr = Schema.AsNum(o.Get("var")); cv = Schema.ToCurve(o.Get("curve")); }
                double x;
                if (v is double d && !double.IsNaN(d) && !double.IsInfinity(d)) x = d;
                else if (v is int iv) x = iv;
                else x = Schema.AsNum(def.def);
                if (cv != null && cv.Count > 0) x *= M.EvalCurve(cv, pos);
                if (vr != 0)
                {
                    double r = Hash.First(Hash.Mix(seed, Hash.Str(key))) * 2 - 1;
                    x = def.IsRelative ? x * (1 + r * vr) : x + r * vr * (def.max - def.min);
                }
                x = M.Clamp(x, def.min, def.max);
                if (def.type == "int") x = M.JsRound(x);
                if (def.type == "angle") x *= Math.PI / 180;
                return x;
            }
            public int I(string key) => (int)N(key);
            public string S(string key) => Raw(key) as string;
            public bool B(string key) => Raw(key) is bool b && b;
            public bool IsFalse(string key) => Raw(key) is bool b && !b;
        }

        public static PlantInstance Compile(Species species, int seed, bool linear = true)
        {
            var ctx = new Ctx { linear = linear };
            int idx = 1;
            Schema.Walk(species.root, (p, _, __) => { ctx.partIndex[p.id] = idx++; });
            uint useed = unchecked((uint)seed);
            uint rootSeed = Hash.Mix(useed, Hash.Str(species.root.id));
            var root = CompileAxis(ctx, species.root, rootSeed, 0, 0, true);
            Surface(new Reader(species.root, rootSeed, 0), root);
            return new PlantInstance { species = species, seed = useed, root = root, days = root.end, partIndex = ctx.partIndex, organs = ctx.count, overflow = ctx.overflow };
        }

        static Organ CompileOrgan(Ctx ctx, Part part, uint seed, double pos, double birth)
        {
            if (ctx.count >= MAX_ORGANS) { ctx.overflow = true; return null; }
            ctx.count++;
            Organ o = null;
            switch (part.type)
            {
                case "axis": o = CompileAxis(ctx, part, seed, pos, birth, false); break;
                case "leaf": o = CompileLeaf(ctx, part, seed, pos, birth); break;
                case "flower": o = CompileFlower(ctx, part, seed, pos, birth); break;
                case "fruit": o = CompileFruit(ctx, part, seed, pos, birth); break;
                case "spines": o = CompileSpines(ctx, part, seed, pos, birth); break;
            }
            if (o != null) Surface(new Reader(part, seed, pos), o);
            return o;
        }

        // поверхность: читается без новых случайных чисел — форма и случайности органа те же, что раньше
        static void Surface(Reader P, Organ o)
        {
            if (o.kind == OrganKind.Spines) return;
            o.gloss = P.N("gloss"); o.sharp = P.N("sharp"); o.soft = P.N("soft"); o.sheen = P.N("sheen"); o.colorVar = P.N("colorVar");
            o.shade = o.kind == OrganKind.Flower ? 0 : P.N("shade");
        }

        // ---------- ось ----------
        static AxisOrgan CompileAxis(Ctx ctx, Part part, uint seed, double pos, double birth, bool isRoot)
        {
            var P = new Reader(part, seed, pos);
            var rng = new Rng(Hash.Mix(seed, 0xA11));
            int n = Math.Max(1, P.I("internodes"));
            double L = P.N("length");
            double spacing = P.N("spacing");
            double t0 = isRoot ? P.N("delay") : birth;
            double D = P.N("duration");
            double q = n > 1 ? M.Clamp(2.2 / (n + 1), 0.22, 1) : 1;
            var ws = new double[n]; double wsum = 0;
            for (int i = 0; i < n; i++) { double w = Math.Pow((i + 0.5) / n, spacing) * (1 + rng.Signed() * 0.12); ws[i] = w; wsum += w; }
            var segs = new Seg[n]; var cum = new double[n + 1];
            double wob = P.N("wobble");
            for (int i = 0; i < n; i++)
            {
                double a = rng.Range(0, M.TAU);
                segs[i] = new Seg
                {
                    len = L * ws[i] / wsum,
                    birth = t0 + (n > 1 ? D * (1 - q) * i / (n - 1) : 0),
                    dur = D * q,
                    wobA = a,
                    wobAng = rng.Signed() * wob,
                };
                cum[i + 1] = cum[i] + segs[i].len;
            }
            var o = new AxisOrgan
            {
                kind = OrganKind.Axis, part = part, pi = ctx.partIndex[part.id], seed = seed, isRoot = isRoot,
                birth = t0, n = n, segs = segs, cum = cum, finalLen = L,
                radius = P.N("thickness"), tip = P.N("tip"), profile = Schema.ToCurve(P.Raw("profile")),
                ribs = P.I("ribs"), ribDepth = P.N("ribDepth"),
            };
            o.ribPhase = rng.Range(0, M.TAU);
            o.cap = P.N("cap"); o.flare = P.N("flare"); o.swell = P.N("swell");
            o.point = P.N("point"); o.smoothJoin = P.N("smoothJoin");
            o.curvature = P.N("curvature");
            o.bendAz = rng.Range(0, M.TAU);
            o.gravity = P.N("gravity"); o.nod = P.N("nod");
            o.colBase = ctx.Conv(P.Raw("colorBase")); o.col = ctx.Conv(P.Raw("color")); o.colYoung = ctx.Conv(P.Raw("colorYoung"));
            o.sway = P.N("sway");
            o.pipe = P.N("pipe"); o.sag = P.N("sag"); o.coil = P.N("coil"); o.helix = P.N("helix"); o.bark = P.N("bark"); o.climb = P.N("climb");
            o.kids = new List<Kid>(); o.end = t0 + D;
            o.rnd = rng.Next();
            foreach (var child in part.children) PlaceChildren(ctx, o, o.seed, o.n, o.segs, o.cum, o.finalLen, child);
            foreach (var k in o.kids) o.end = Math.Max(o.end, k.o.end);
            return o;
        }

        struct Spot { public int seg; public double frac, az, pos, time; public int order; public bool center; }

        // ---------- расположение детей ----------
        static void PlaceChildren(Ctx ctx, Organ parent, uint parentSeed, int n, Seg[] segs, double[] cum, double finalLen, Part part)
        {
            if (!Schema.Types.ContainsKey(part.type)) return;
            uint ph = Hash.Str(part.id);
            var PP = new Reader(part, Hash.Mix(parentSeed, ph), 0.5);
            string attach = PP.S("attach") ?? "nodes";
            var prng = new Rng(Hash.Mix(parentSeed, ph ^ 0x5bd1e995u));
            double turn = PP.N("turn"), jit = PP.N("jitter"), skip = PP.N("skip"), stagger = PP.N("stagger");
            double rndAz = prng.Range(0, M.TAU);
            double baseAz = PP.IsFalse("randomTurn") ? PP.N("phase") : rndAz;
            var spots = new List<Spot>();

            if (parent is FlowerOrgan fl)
            {
                // у цветка дети растут из центра после раскрытия
                int cnt = PP.I("count");
                for (int k = 0; k < cnt; k++)
                {
                    double j = prng.Signed() * jit, sk = prng.Next();
                    if (sk < skip) continue;
                    // положение — как у самого цветка на оси: кривые параметров плода идут вдоль кисти (крупные плоды у основания)
                    spots.Add(new Spot { center = true, az = baseAz + k * M.TAU / cnt + j, pos = fl.pos, time = fl.openStart + fl.openDur, order = k });
                }
            }
            else
            {
                var ax = (AxisOrgan)parent;
                double total = Math.Max(1e-6, finalLen);
                void Locate(double s, out int seg, out double frac)
                {
                    double x = M.Clamp(s, 0, 1) * total;
                    int i = 0;
                    while (i < n - 1 && cum[i + 1] < x) i++;
                    seg = i; frac = M.Clamp((x - cum[i]) / Math.Max(1e-6, segs[i].len), 0, 1);
                }
                if (attach == "center") attach = "tip";
                if (attach == "nodes")
                {
                    int per = PP.I("perNode"); double from = PP.N("from"), to = PP.N("to");
                    int ni = 0;
                    for (int j = 1; j < n; j++)
                    {
                        double s = cum[j] / total;
                        if (s < from - 1e-6 || s > to + 1e-6) continue;
                        for (int k = 0; k < per; k++)
                        {
                            double jv = prng.Signed() * jit, sk = prng.Next();
                            if (sk < skip) continue;
                            spots.Add(new Spot { seg = j - 1, frac = 1, az = baseAz + ni * turn + k * M.TAU / per + jv, pos = s, time = segs[j - 1].birth, order = 0 });
                        }
                        ni++;
                    }
                }
                else if (attach == "along")
                {
                    int cnt = PP.I("count"); double from = PP.N("from"), to = PP.N("to");
                    int ribs = PP.B("onRibs") && ax.ribs > 0 ? ax.ribs : 0;
                    int rows = ribs > 0 ? ribs : 1;
                    for (int r = 0; r < rows; r++)
                    {
                        for (int k = 0; k < cnt; k++)
                        {
                            double jv = prng.Signed() * jit, sk = prng.Next();
                            if (sk < skip) continue;
                            double t = (k + 0.5 + (ribs > 0 ? (r % 2) * 0.5 - 0.25 : 0)) / cnt;
                            double s = from + (to - from) * M.Clamp(t, 0, 1);
                            Locate(s, out int seg, out double frac);
                            double az = ribs > 0 ? ax.ribPhase + r * M.TAU / ribs + jv * 0.15 : baseAz + k * turn + jv;
                            spots.Add(new Spot { seg = seg, frac = frac, az = az, pos = s, time = segs[seg].birth + frac * segs[seg].dur * 0.7, order = k });
                        }
                    }
                }
                else if (attach == "tip")
                {
                    int cnt = PP.I("count");
                    for (int k = 0; k < cnt; k++)
                    {
                        double jv = prng.Signed() * jit, sk = prng.Next();
                        if (sk < skip) continue;
                        spots.Add(new Spot { seg = n - 1, frac = 1, az = baseAz + k * M.TAU / cnt + jv, pos = cnt > 1 ? (double)k / (cnt - 1) : 1, time = segs[n - 1].birth, order = k });
                    }
                }
                else // base
                {
                    int cnt = PP.I("count");
                    for (int k = 0; k < cnt; k++)
                    {
                        double jv = prng.Signed() * jit, sk = prng.Next();
                        if (sk < skip) continue;
                        spots.Add(new Spot { seg = 0, frac = 0, az = baseAz + k * turn + jv, pos = cnt > 1 ? (double)k / (cnt - 1) : 0, time = segs[0].birth, order = k });
                    }
                }
            }

            for (int i = 0; i < spots.Count; i++)
            {
                var sp = spots[i];
                uint seed = Hash.Mix(parentSeed, Hash.Mix(ph, (uint)(i + 1)));
                var P = new Reader(part, seed, sp.pos);
                double birth = sp.time + P.N("delay") + sp.order * stagger;
                var organ = CompileOrgan(ctx, part, seed, sp.pos, birth);
                if (organ == null) continue;
                parent.kids.Add(new Kid { o = organ, seg = sp.seg, frac = sp.frac, center = sp.center, az = sp.az, angle = P.N("angle") });
                if (part.type == "spines" && attach == "along" && PP.B("onRibs") && parent is AxisOrgan pa && pa.ribs > 0 && pa.areoles == null)
                    pa.areoles = new Areoles { from = PP.N("from"), to = PP.N("to"), count = PP.N("count"), organ = (SpinesOrgan)organ };
            }
        }

        // ---------- лист ----------
        static LeafOrgan CompileLeaf(Ctx ctx, Part part, uint seed, double pos, double birth)
        {
            var P = new Reader(part, seed, pos);
            var rng = new Rng(Hash.Mix(seed, 0x1EAF));
            double irr = P.N("irregular");
            double dur = P.N("duration");
            var o = new LeafOrgan { kind = OrganKind.Leaf, part = part, pi = ctx.partIndex[part.id], birth = birth, dur = dur, end = birth + dur };
            double lr = rng.Signed();
            o.length = P.N("length") * (1 + lr * 0.12 * irr) * (rng.Chance(0.12 * irr) ? 0.72 : 1);
            o.width = P.N("width") * (1 + rng.Signed() * 0.12 * irr);
            o.shapeA = Math.Log(0.5) / Math.Log(P.N("widest")); o.shapeB = M.Lerp(0.4, 1.6, P.N("pointy"));
            o.petiole = P.N("petiole"); o.petioleWidth = P.N("petioleWidth"); o.thickness = P.N("thickness");
            o.fold = P.N("fold");
            o.droop = P.N("droop") * (1 + rng.Signed() * 0.25 * irr);
            o.curl = P.N("curl"); o.wave = P.N("wave");
            o.twist = rng.Signed() * 0.45 * irr; o.lateral = rng.Signed() * 0.35 * irr; o.asym = rng.Signed() * 0.14 * irr;
            o.angJ = rng.Signed() * 0.18 * irr; o.phase = rng.Range(0, M.TAU); o.sway = P.N("sway");
            o.col = ctx.Conv(P.Raw("color")); o.light = ctx.Conv(P.Raw("colorLight")); o.young = ctx.Conv(P.Raw("colorYoung"));
            o.tipCol = ctx.Conv(P.Raw("tipColor")); o.tipAmount = P.N("tipAmount"); o.tint = rng.Next() * 0.15;
            o.teethCode = EdgeCode(P.N("teeth"), P.N("teethDepth")); o.lobeCode = EdgeCode(P.N("lobes"), P.N("lobeDepth"));
            o.notch = P.N("notch"); o.heart = P.N("heart"); o.veins = P.N("veins"); o.rnd = rng.Next();
            o.cluster = P.I("cluster"); o.widest = P.N("widest"); o.pointy = P.N("pointy");
            o.edgeTint = P.N("edgeTint"); o.youth = P.N("youth");
            // форма 0.7 — без новых случайных чисел: у старых видов листья те же
            // уточнения читаем, только когда включено то, что они уточняют: листьев тысячи, а параметр без дела — лишняя работа
            o.acumen = P.N("acumen");
            if (o.heart > 0) { o.hShape = P.N("heartShape"); o.hAng = P.N("heartAngle"); o.sinus = P.N("sinus"); }
            o.palm = P.I("palm");
            if (o.palm > 0) { o.palmSpread = P.N("palmSpread"); o.palmDepth = P.N("palmDepth"); o.palmLen = P.N("palmLen"); }
            o.splits = P.I("splits");
            if (o.splits > 0) { o.splitDepth = P.N("splitDepth"); o.splitWidth = P.N("splitWidth"); }
            o.holes = P.I("holes");
            if (o.holes > 0) { o.holeSize = P.N("holeSize"); o.holePos = P.N("holePos"); o.holeLen = P.N("holeLen"); }
            if (o.splits > 0 || o.holes > 0) o.cutJitter = P.N("cutJitter");
            o.veinCount = P.I("veinCount"); o.veinAngle = P.N("veinAngle"); o.veinCurve = P.N("veinCurve");
            o.relief = P.N("relief"); o.petioleBend = P.N("petioleBend"); o.bladeAngle = P.N("bladeAngle");
            return o;
        }

        // ---------- цветок ----------
        static FlowerOrgan CompileFlower(Ctx ctx, Part part, uint seed, double pos, double birth)
        {
            var P = new Reader(part, seed, pos);
            var rng = new Rng(Hash.Mix(seed, 0xF10E));
            double irr = P.N("irregular");
            double budDur = P.N("bud"), openDur = P.N("bloom"), openStart = birth + budDur;
            int np = P.I("petals"), layers = P.I("layers");
            double rot0 = rng.Range(0, M.TAU);
            var o = new FlowerOrgan { kind = OrganKind.Flower, part = part, pi = ctx.partIndex[part.id], seed = seed, birth = birth, budDur = budDur, openStart = openStart, openDur = openDur, pos = pos };
            for (int layer = 0; layer < layers; layer++)
            {
                for (int i = 0; i < np; i++)
                {
                    var pt = new Petal();
                    pt.az = rot0 + (i + layer * 0.5) / np * M.TAU + rng.Signed() * 0.1 * irr;
                    pt.lenS = (1 + rng.Signed() * 0.1 * irr) * Math.Pow(0.76, layer);
                    pt.angJ = rng.Signed() * 0.12 * irr; pt.twist = rng.Signed() * 0.25 * irr;
                    pt.lateral = rng.Signed() * 0.18 * irr; pt.asym = rng.Signed() * 0.08 * irr;
                    pt.layer = layer;
                    pt.open = openStart + (layer * 0.06 + rng.Next() * 0.05 * irr) * openDur;
                    pt.phase = rng.Range(0, M.TAU);
                    o.petals.Add(pt);
                }
            }
            int ns = P.I("sepals");
            for (int i = 0; i < ns; i++)
            {
                var sp = new Sepal();
                sp.az = rot0 + (i + 0.5) / ns * M.TAU + rng.Signed() * 0.12 * irr;
                sp.lenS = 1 + rng.Signed() * 0.15 * irr;
                sp.angJ = rng.Signed() * 0.15 * irr; sp.twist = rng.Signed() * 0.3 * irr;
                o.sepals.Add(sp);
            }
            o.size = P.N("size"); o.width = P.N("width");
            o.shapeA = Math.Log(0.5) / Math.Log(P.N("widest")); o.shapeB = M.Lerp(1.3, 0.4, P.N("round"));
            o.open = P.N("open"); o.cup = P.N("cup"); o.curl = P.N("curl"); o.ruffle = P.N("ruffle");
            o.center = P.N("center"); o.centerHeight = P.N("centerHeight"); o.sepalSize = P.N("sepalSize");
            o.petalBase = ctx.Conv(P.Raw("petalBase")); o.petal = ctx.Conv(P.Raw("petal")); o.petalTip = ctx.Conv(P.Raw("petalTip"));
            o.centerCol = ctx.Conv(P.Raw("centerColor")); o.sepalCol = ctx.Conv(P.Raw("sepalColor"));
            o.sway = P.N("sway"); o.phase = rng.Range(0, M.TAU); o.kids = new List<Kid>();
            o.stalk = P.N("stalk"); o.notch = P.N("notch"); o.fringe = P.N("fringe"); o.veins = P.N("veins"); o.rnd = rng.Next(); o.tube = P.N("tube");
            foreach (var child in part.children) PlaceChildren(ctx, o, o.seed, 0, null, null, 0, child);
            double wither = P.N("wither");
            o.witherStart = wither > 0 ? openStart + openDur + wither : (o.kids.Count > 0 ? openStart + openDur + 0.5 : double.PositiveInfinity);
            o.witherDur = Math.Max(0.5, openDur * 0.7);
            o.end = openStart + openDur;
            if (!double.IsInfinity(o.witherStart)) o.end = Math.Max(o.end, o.witherStart + o.witherDur);
            foreach (var k in o.kids) o.end = Math.Max(o.end, k.o.end);
            return o;
        }

        // ---------- плод ----------
        static FruitOrgan CompileFruit(Ctx ctx, Part part, uint seed, double pos, double birth)
        {
            var P = new Reader(part, seed, pos);
            var rng = new Rng(Hash.Mix(seed, 0xF2017));
            double irr = P.N("irregular");
            double dur = P.N("duration"), ripenStart = birth + P.N("ripenDelay"), ripenDur = P.N("ripen");
            var o = new FruitOrgan
            {
                kind = OrganKind.Fruit, part = part, pi = ctx.partIndex[part.id], birth = birth, dur = dur, ripenStart = ripenStart, ripenDur = ripenDur,
                end = Math.Max(birth + dur, ripenStart + ripenDur),
            };
            o.size = P.N("size") * (1 + rng.Signed() * 0.1 * irr);
            o.elong = P.N("elong") * (1 + rng.Signed() * 0.06 * irr);
            o.lobes = P.I("lobes"); o.lobeDepth = P.N("lobeDepth"); o.point = P.N("point"); o.dent = P.N("dent");
            o.stalk = P.N("stalk"); o.hang = P.N("hang"); o.calyx = P.I("calyx"); o.calyxSize = P.N("calyxSize");
            o.unripe = ctx.Conv(P.Raw("unripe")); o.ripe = ctx.Conv(P.Raw("ripe")); o.stalkCol = ctx.Conv(P.Raw("stalkColor"));
            o.sway = P.N("sway");
            o.lobePhase = rng.Range(0, M.TAU);
            o.squash = 1 + rng.Signed() * 0.08 * irr;
            o.tilt = rng.Signed() * 0.25 * irr;
            o.calyxRot = rng.Range(0, M.TAU);
            o.grains = P.I("grains"); o.awn = P.N("awn"); o.awnCol = ctx.Conv(P.Raw("awnColor"));
            o.turn = P.N("turn"); o.turnCol = ctx.Conv(P.Raw("turnColor"));
            o.rnd = rng.Next();
            return o;
        }

        // ---------- колючки ----------
        static SpinesOrgan CompileSpines(Ctx ctx, Part part, uint seed, double pos, double birth)
        {
            var P = new Reader(part, seed, pos);
            var rng = new Rng(Hash.Mix(seed, 0x5917E));
            int per = P.I("perCluster"); double spread = P.N("spread");
            var o = new SpinesOrgan { kind = OrganKind.Spines, part = part, pi = ctx.partIndex[part.id], birth = birth };
            bool central = per >= 3;
            for (int s = 0; s < per; s++)
            {
                if (central && s == 0)
                {
                    double th = rng.Next() * 0.15, phi = rng.Range(0, M.TAU);
                    o.spines.Add(new Spine { theta = th, phi = phi, lenS = 1.25 });
                    continue;
                }
                int k = central ? s - 1 : s, cnt = central ? per - 1 : per;
                double theta = spread * (0.75 + rng.Next() * 0.35);
                double ph = (double)k / cnt * M.TAU + rng.Signed() * 0.3;
                double lenS = 0.7 + rng.Next() * 0.4;
                o.spines.Add(new Spine { theta = theta, phi = ph, lenS = lenS });
            }
            double dur = P.N("duration");
            o.dur = dur; o.end = birth + dur;
            o.length = P.N("length"); o.thick = P.N("thickness"); o.areole = P.N("areole");
            o.col = ctx.Conv(P.Raw("color")); o.tipCol = ctx.Conv(P.Raw("tipColor")); o.areoleCol = ctx.Conv(P.Raw("areoleColor"));
            o.rnd = rng.Next();
            return o;
        }
    }
}
