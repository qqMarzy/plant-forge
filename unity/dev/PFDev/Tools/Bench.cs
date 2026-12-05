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
        public static string Gen(int n)
        {
            var log = new List<string> { $"GEN BENCH median of {n} (generator {Builder.GeneratorVersion})" };
            double totalMs = 0;
            foreach (var id in Shots.All)
            {
                var sp = Shots.Find(id);
                if (!sp) continue;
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
            log.Add($"Σ adult build, all 8: {totalMs:F1} ms; managed heap {GC.GetTotalMemory(false) / 1048576.0:F1} MB, Unity alloc {Profiler.GetTotalAllocatedMemoryLong() / 1048576.0:F0} MB");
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

        static double Median(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            var a = xs.OrderBy(x => x).ToList();
            int m = a.Count / 2;
            return a.Count % 2 == 1 ? a[m] : (a[m - 1] + a[m]) * 0.5;
        }
    }
}
