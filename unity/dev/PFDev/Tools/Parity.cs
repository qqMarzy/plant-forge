// Сверка C#-ядра с эталоном JS (PFDev/parity-ref.json → PFDev/parity.txt)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using PlantForge;

namespace PFDev
{
    public static class Parity
    {
        static double D(object o) => Convert.ToDouble(o, CultureInfo.InvariantCulture);
        static string F(double x) => x.ToString("R", CultureInfo.InvariantCulture);

        public static string Run() => Run("");
        public static string Run(string only)
        {
            var txt = File.ReadAllText(Path.Combine(Harness.Root, "parity-ref.json"));
            var root = (JObj)Json.Parse(txt);
            var specs = (JObj)root.Get("species");
            var cases = (List<object>)root.Get("cases");
            var sb = new StringBuilder();
            var parsed = new Dictionary<string, Species>();
            var insts = new Dictionary<string, PlantInstance>();
            int ok = 0, bad = 0, total = 0;
            double worst = 0;
            var B = new MeshBuilder();
            var sw = Stopwatch.StartNew();
            double buildMs = 0; int builds = 0;
            foreach (var co in cases)
            {
                var c = (JObj)co;
                string id = (string)c.Get("id");
                if (only.Length > 0 && id != only) continue;
                int seed = (int)D(c.Get("seed"));
                double frac = D(c.Get("frac"));
                bool wall = c.Get("wall") is bool w && w;
                if (!parsed.TryGetValue(id, out var sp)) parsed[id] = sp = Species.FromJson((JObj)specs.Get(id));
                string key = id + "/" + seed;
                if (!insts.TryGetValue(key, out var inst)) insts[key] = inst = Compiler.Compile(sp, seed);
                var env = wall ? PlantEnv.Wall(-0.18) : null;
                double days = D(c.Get("days"));
                var head = $"{id} seed={seed} frac={frac} wall={wall}";
                var issues = new List<string>();
                if (Math.Abs(inst.days - days) > 1e-9 * Math.Max(1, days)) issues.Add($"days {F(inst.days)} vs {F(days)}");
                if (inst.organs != (int)D(c.Get("organs"))) issues.Add($"organs {inst.organs} vs {D(c.Get("organs"))}");
                double age = days * frac;
                var b = Builder.MeasurePlant(inst, age, env);
                double size = Builder.PlantSize(b), sizeRef = D(c.Get("size"));
                if (Math.Abs(size - sizeRef) > 1e-9 * sizeRef) issues.Add($"size {F(size)} vs {F(sizeRef)}");
                var lods = (List<object>)c.Get("lods");
                for (int lod = 0; lod < 4; lod++)
                {
                    var r = (JObj)lods[lod];
                    var t0 = sw.Elapsed.TotalMilliseconds;
                    Builder.BuildMesh(inst, age, lod, sizeRef, 1, env, B);
                    buildMs += sw.Elapsed.TotalMilliseconds - t0; builds++;
                    var s = Sums(B);
                    string[] names = { "vc", "tris", "ni", "nimp", "cpos", "cnrm", "ccol", "cuv", "cflex", "csh", "csh2", "cidx" };
                    var lodIssues = new List<string>();
                    for (int k = 0; k < names.Length; k++)
                    {
                        double want = D(r.Get(names[k])), got = s[k];
                        double rel = Math.Abs(got - want) / Math.Max(1, Math.Abs(want));
                        if (k >= 4) worst = Math.Max(worst, rel);
                        if (k < 4 ? got != want : rel > 1e-7) lodIssues.Add($"{names[k]} {F(got)} vs {F(want)}");
                    }
                    if (lodIssues.Count > 0) issues.Add($"L{lod}: " + string.Join(", ", lodIssues));
                }
                total++;
                if (issues.Count == 0) { ok++; sb.Append("OK   ").Append(head).Append('\n'); }
                else { bad++; sb.Append("DIFF ").Append(head).Append('\n'); foreach (var i in issues) sb.Append("     ").Append(i).Append('\n'); }
            }
            var summary = $"parity: {ok}/{total} ok, {bad} differ; worst checksum rel {worst:E2}; build avg {buildMs / Math.Max(1, builds):F2} ms over {builds} builds; total {sw.Elapsed.TotalSeconds:F1} s";
            File.WriteAllText(Path.Combine(Harness.Root, "parity.txt"), summary + "\n" + sb, new UTF8Encoding(false));
            return summary;
        }

        static double[] Sums(MeshBuilder B)
        {
            double cpos = 0, cnrm = 0, ccol = 0, cuv = 0, cflex = 0, csh = 0, csh2 = 0;
            var V = B.verts;
            for (int i = 0; i < B.vc; i++)
            {
                var v = V[i];
                cpos += (double)v.px + 2 * (double)v.py + 3 * (double)v.pz;
                cnrm += (double)v.nx + 2 * (double)v.ny + 3 * (double)v.nz;
                ccol += (double)v.r + 2 * (double)v.g + 3 * (double)v.b;
                cuv += (double)v.u + 2 * (double)v.v + 3 * (double)v.kind + 4 * (double)v.rnd;
                cflex += (double)v.fb + 2 * (double)v.ff + 3 * (double)v.part;
                csh += (double)v.s0 + 2 * (double)v.s1 + 3 * (double)v.s2 + 4 * (double)v.s3;
                csh2 += (double)v.t0 + 2 * (double)v.t1 + 3 * (double)v.t2 + 4 * (double)v.t3;
            }
            double cidx = 0; int k = 0;
            foreach (var x in B.indices) { cidx += (double)x * ((k % 13) + 1); k++; }
            foreach (var x in B.indicesImp) { cidx += (double)x * ((k % 13) + 1); k++; }
            return new double[] { B.vc, B.Tris, B.indices.Count, B.indicesImp.Count, cpos, cnrm, ccol, cuv, cflex, csh, csh2, cidx };
        }
    }
}
