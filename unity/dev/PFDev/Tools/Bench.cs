// Стоимость генерации: каждый вид взрослым (и на 50 %) — сборка вида, замер размера и меш каждого уровня.
// Медиана из N повторов; перед сборкой вида и перед каждым уровнем — сборка мусора (вне замера): так в замер не попадает
// пауза сборщика из-за мусора предыдущего шага. Отдельно — сколько памяти выделяет каждый шаг (это и есть будущие паузы).
//   invoke PFDev.Bench Gen 15  → строка на вид: мс компиляции, мс уровней 0–3, треугольники, вершины, память мешей
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using PlantForge;
using UnityEngine;
using UnityEngine.Profiling;

namespace PFDev
{
    public static class Bench
    {
        public static string Gen(int n) => GenFor(n, Shots.All);
        /// <summary>То же для своих видов: ids через запятую (варианты для сравнения).</summary>
        public static string Ids(int n, string ids) => GenFor(n, ids.Split(','));

        static string GenFor(int n, IEnumerable<string> ids)
        {
            var log = new List<string> { $"GEN BENCH median of {n} (generator {Builder.GeneratorVersion})" };
            double totalMs = 0; int count = 0;
            foreach (var id in ids)
            {
                var sp = Shots.Find(id);
                if (!sp) { log.Add($"{id}: не найден"); continue; }
                count++;
                foreach (var growth in new[] { 1.0, 0.5 })
                {
                    var sw = new Stopwatch();
                    var comp = new List<double>(); var lodMs = new List<double>[4]; var tris = new int[4]; var verts = new int[4];
                    var allocKB = new double[4]; double compKB = 0;
                    for (int l = 0; l < 4; l++) lodMs[l] = new List<double>();
                    for (int r = 0; r < n + 1; r++)
                    {
                        GC.Collect(); GC.WaitForPendingFinalizers();
                        long a0 = Profiler.GetMonoUsedSizeLong(); int g0 = GC.CollectionCount(0);
                        sw.Restart();
                        var inst = Compiler.Compile(sp.Species, 7);
                        sw.Stop(); if (r > 0) comp.Add(sw.Elapsed.TotalMilliseconds);
                        compKB = GC.CollectionCount(0) == g0 ? (Profiler.GetMonoUsedSizeLong() - a0) / 1024.0 : double.NaN;
                        double age = growth * inst.days;
                        double size = Builder.PlantSize(Builder.MeasurePlant(inst, Builder.SizeAge(age, inst.days), null));
                        for (int l = 0; l < 4; l++)
                        {
                            // сборка мусора перед каждым уровнем: замер — работа самой сборки, без чужого мусора
                            GC.Collect(); GC.WaitForPendingFinalizers();
                            a0 = Profiler.GetMonoUsedSizeLong(); g0 = GC.CollectionCount(0);
                            sw.Restart();
                            var B = Builder.BuildMesh(inst, age, l, size, 1, null);
                            sw.Stop();
                            // выделено за сборку ≈ прирост занятой кучи (сборщик перед замером только что отработал);
                            // если сборщик сработал внутри — значение неизвестно (NaN)
                            allocKB[l] = GC.CollectionCount(0) == g0 ? (Profiler.GetMonoUsedSizeLong() - a0) / 1024.0 : double.NaN;
                            if (r > 0) lodMs[l].Add(sw.Elapsed.TotalMilliseconds);
                            tris[l] = B.Tris; verts[l] = B.vc;
                        }
                    }
                    var med = lodMs.Select(Median).ToArray();
                    double sum = med.Sum();
                    if (growth == 1) totalMs += sum;
                    long bytes = verts.Sum() * 100L + tris.Sum() * 12L;
                    log.Add($"{id}@{growth:0.#}: compile {Median(comp):F2} ms; LOD0–3 {string.Join(" / ", med.Select(x => x.ToString("F2")))} ms (Σ {sum:F2}); " +
                            $"tris {string.Join("/", tris)}; verts {string.Join("/", verts)}; mesh ≈{bytes / 1024.0:F0} KB; " +
                            $"alloc compile {compKB:F0} KB, LOD0–3 {string.Join(" / ", allocKB.Select(x => x.ToString("F0")))} KB");
                }
            }
            log.Add($"Σ adult build, all {count}: {totalMs:F1} ms; managed heap {GC.GetTotalMemory(false) / 1048576.0:F1} MB, Unity alloc {Profiler.GetTotalAllocatedMemoryLong() / 1048576.0:F0} MB");
            return string.Join("\n", log);
        }

        // Где тратится время уровня: время сборки уровня lod без каждой части по очереди (со всеми её детьми).
        // Размер растения общий — у всех вариантов та же детализация, что у полного вида.
        //   invoke PFDev.Bench Parts tomato 1 9
        public static string Parts(string id, int lod, int n)
        {
            var sp = Shots.Find(id);
            if (!sp) return "no species " + id;
            var full = sp.Species;
            var log = new List<string> { $"PARTS {id} LOD{lod} median of {n} (generator {Builder.GeneratorVersion})" };
            var inst0 = Compiler.Compile(full, 7);
            double size0 = Builder.PlantSize(Builder.MeasurePlant(inst0, Builder.SizeAge(inst0.days, inst0.days), null));
            double Time(Species s, out int tris)
            {
                var times = new List<double>(); var sw = new Stopwatch(); tris = 0;
                for (int r = 0; r < n + 1; r++)
                {
                    var inst = Compiler.Compile(s, 7);
                    GC.Collect(); GC.WaitForPendingFinalizers();
                    sw.Restart();
                    var B = Builder.BuildMesh(inst, inst.days, lod, size0, 1, null);
                    sw.Stop();
                    if (r > 0) times.Add(sw.Elapsed.TotalMilliseconds);
                    tris = B.Tris;
                }
                return Median(times);
            }
            double tFull = Time(full, out int trisFull);
            log.Add($"full {tFull:F2} ms, tris {trisFull}");
            var paths = new List<(string name, int[] path)>();
            void Walk(Part p, List<int> path)
            {
                for (int i = 0; i < p.children.Count; i++)
                {
                    var q = new List<int>(path) { i };
                    paths.Add((p.children[i].name, q.ToArray()));
                    Walk(p.children[i], q);
                }
            }
            Walk(full.root, new List<int>());
            foreach (var (name, path) in paths)
            {
                var s = Species.FromJson(full.ToJson());
                Part par = s.root;
                for (int k = 0; k < path.Length - 1; k++) par = par.children[path[k]];
                par.children.RemoveAt(path[path.Length - 1]);
                double t = Time(s, out int tr);
                log.Add($"  {new string('.', 2 * (path.Length - 1))}−{name}: {t:F2} ms (Δ {t - tFull:+0.00;-0.00}), tris {tr}");
            }
            return string.Join("\n", log);
        }

        // Разброс по зёрнам: взрослое растение у зёрен 1…count — высота, ширина, органы, цветки и плоды, треугольники LOD0.
        // Медиана и крайние значения; «выбросы» — зёрна, у которых высота или ширина дальше ±40 % от медианы.
        //   invoke PFDev.Bench Seeds tomato 100
        public static string Seeds(string id, int count)
        {
            var sp = Shots.Find(id);
            if (!sp) return "no species " + id;
            var h = new List<double>(); var w = new List<double>(); var org = new List<double>(); var fl = new List<double>();
            var fr = new List<double>(); var tri = new List<double>(); var seeds = new List<int>();
            for (int seed = 1; seed <= count; seed++)
            {
                var inst = Compiler.Compile(sp.Species, seed);
                var b = Builder.MeasurePlant(inst, inst.days, null);
                double size = Builder.PlantSize(b);
                h.Add(b.max.y); w.Add(Math.Max(b.max.x - b.min.x, b.max.z - b.min.z)); org.Add(inst.organs);
                var dev = Development.Census(inst, inst.days);
                fl.Add(dev.flowers + dev.withered); fr.Add(dev.fruits);
                tri.Add(Builder.BuildMesh(inst, inst.days, 0, size, 1, null).Tris);
                seeds.Add(seed);
            }
            string Stat(string name, List<double> xs, string f)
            {
                var a = xs.OrderBy(x => x).ToList();
                double P(double q) => a[(int)Math.Round(q * (a.Count - 1))];
                return $"{name} {P(0).ToString(f)} / {P(0.1).ToString(f)} / {Median(xs).ToString(f)} / {P(0.9).ToString(f)} / {P(1).ToString(f)}";
            }
            double mh = Median(h), mw = Median(w);
            var outl = seeds.Where((s, i) => Math.Abs(h[i] / mh - 1) > 0.4 || Math.Abs(w[i] / mw - 1) > 0.4).ToList();
            return $"SEEDS {id} ×{count} (generator {Builder.GeneratorVersion}), min / p10 / median / p90 / max\n  " + string.Join("\n  ", new[]
            {
                Stat("height m", h, "F3"), Stat("width m", w, "F3"), Stat("organs", org, "F0"), Stat("flowers", fl, "F0"),
                Stat("fruits", fr, "F0"), Stat("tris LOD0", tri, "F0"),
                $"outliers (±40 % height/width): {outl.Count}" + (outl.Count > 0 ? " — seeds " + string.Join(", ", outl.Take(20)) : "")
            });
        }

        static double Median(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            var a = xs.OrderBy(x => x).ToList();
            int m = a.Count / 2;
            return a.Count % 2 == 1 ? a[m] : (a[m - 1] + a[m]) * 0.5;
        }
    }
}
