// Plant Forge · автотесты публичного API растения (GrowingPlant.Create / SetAge / GetState / ApplyState / события).
// Запуск в Play Mode: invoke PFDev.ApiTest Run. Кадры прогоняет сам (EditorApplication.Step), поэтому работает и когда
// окно редактора не в фокусе. Растения сцены на время теста выключаются, камера ставится в пустое место. Итог — в result.log.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using PlantForge;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PFDev
{
    public static class ApiTest
    {
        const string PresetsFolder = "Packages/com.qqmarzy.plantforge/Presets";
        static readonly Vector3 Origin = new Vector3(1000, 0, 1000);
        static StringBuilder log;
        static int pass, fail;
        static readonly List<GameObject> made = new List<GameObject>();
        static List<PlantSpecies> presets;
        static Camera cam;

        static FieldInfo F(string n) => typeof(GrowingPlant).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo fBuilt = F("builtAge"), fMorphA = F("morphA"), fPendB = F("pendB"), fDirty = F("dirty");
        static readonly MethodInfo mStale = typeof(GrowingPlant).GetMethod("Staleness", BindingFlags.Instance | BindingFlags.NonPublic);

        public static string Run()
        {
            if (!EditorApplication.isPlaying) return "not playing";
            cam = Camera.main;
            if (!cam) return "no camera";
            if (fBuilt == null || fMorphA == null || fPendB == null || fDirty == null || mStale == null) return "internals not found";
            log = new StringBuilder("API TEST\n");
            pass = fail = 0;
            int errors = 0;
            void OnLog(string c, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; log.Append("  ! console: ").Append(c).Append('\n'); } }
            bool wasPaused = EditorApplication.isPaused;
            EditorApplication.isPaused = true;
            var hidden = Object.FindObjectsByType<GrowingPlant>().Select(p => p.gameObject).Where(g => g.activeSelf).ToList();
            foreach (var g in hidden) g.SetActive(false);
            Behaviour controller = null;
            foreach (var b in cam.GetComponentsInParent<Behaviour>())
                if (b.GetType().Name == "FirstPersonController" && b.enabled) { controller = b; b.enabled = false; }
            var camPos = cam.transform.position; var camRot = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(Origin + new Vector3(0, 1.6f, 0), Quaternion.Euler(8, 0, 0));
            Application.logMessageReceived += OnLog;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                presets = AssetDatabase.FindAssets("t:PlantSpecies", new[] { PresetsFolder })
                    .Select(g => AssetDatabase.LoadAssetAtPath<PlantSpecies>(AssetDatabase.GUIDToAssetPath(g))).Where(s => s).OrderBy(s => s.name).ToList();
                Check(presets.Count == 9, "пресеты найдены", string.Join(", ", presets.Select(s => s.name)));
                // зерно, заданное в Create, должно дойти до растения: если GrowingPlant меняет его сам (правка в проекте),
                // проверки повторяемости (одинаковые меши при одинаковом зерне) теряют смысл — предупредить сразу
                var probe = GrowingPlant.Create(presets[0], 12345, 0.5f, GrowthMode.External, Origin + new Vector3(0, 0, -50), Quaternion.identity);
                if (probe.seed != 12345) log.Append($"  ⚠ зерно из Create не дошло до растения (стало {probe.seed}) — GrowingPlant меняет его сам; проверки повторяемости ниже не сравнимы\n");
                Object.Destroy(probe.gameObject);
                var daisy = Preset("Ромашка");
                var tomato = Preset("Томат");
                Create(daisy);
                Identity(daisy);
                AtStage(daisy);
                External(daisy);
                Auto(daisy);
                SaveRestore(tomato);
                Restart(daisy);
                Events(daisy);
                Census();
                Examples(tomato);
                Bake(tomato);
                foreach (var s in presets) Preset(s);
                Timings(tomato);
            }
            catch (Exception e) { fail++; log.Append("  ✘ исключение: ").Append(e).Append('\n'); }
            finally
            {
                foreach (var g in made) if (g) Object.Destroy(g);
                made.Clear();
                Frames(1);
                foreach (var g in hidden) if (g) g.SetActive(true);
                cam.transform.SetPositionAndRotation(camPos, camRot);
                if (controller) controller.enabled = true;
                Application.logMessageReceived -= OnLog;
                EditorApplication.isPaused = wasPaused;
            }
            log.Append($"API TEST: {pass} passed, {fail} failed, console errors {errors}, {sw.Elapsed.TotalSeconds:F1} s\n");
            Harness.Append("result.log", log.ToString());
            return $"{pass} passed, {fail} failed, console errors {errors}";
        }

        // ---------- отладка: растения, которые после остановки не доводятся точно ----------
        public static string ProbeSettle(string species = "Ромашка", int n = 12)
        {
            if (!EditorApplication.isPlaying) return "not playing";
            cam = Camera.main;
            if (!cam) return "no camera";
            var sb = new StringBuilder("SETTLE PROBE " + species + "\n");
            bool wasPaused = EditorApplication.isPaused;
            EditorApplication.isPaused = true;
            var hidden = Object.FindObjectsByType<GrowingPlant>().Select(q => q.gameObject).Where(g => g.activeSelf).ToList();
            foreach (var g in hidden) g.SetActive(false);
            var camPos = cam.transform.position; var camRot = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(Origin + new Vector3(0, 1.6f, 0), Quaternion.Euler(8, 0, 0));
            int bad = 0;
            try
            {
                var sp = AssetDatabase.FindAssets("t:PlantSpecies", new[] { PresetsFolder })
                    .Select(g => AssetDatabase.LoadAssetAtPath<PlantSpecies>(AssetDatabase.GUIDToAssetPath(g))).First(q => q && q.name == species);
                for (int k = 0; k < n; k++)
                {
                    float g0 = 0.1f + 0.06f * k;
                    var x = New(sp, 100 + k, g0, k % 2 == 0 ? GrowthMode.Auto : GrowthMode.External, 3);
                    double days = x.GrowthDuration;
                    if (x.Mode == GrowthMode.Auto) { x.daysPerSecond = (float)(days / 10); Frames(25); x.PauseGrowth(); Frames(50); }
                    else for (int i = 1; i <= 120; i++) { if (i % 15 == 0) x.AdvanceAge(0.002 * days); Frames(1); }
                    int rb = 0; x.Rebuilt += () => rb++;
                    bool ok = false; int f = 0;
                    for (; f < 300 && !ok; f++) { ok = Exact(x, x.LodForCamera(cam)); if (!ok) Frames(1); }
                    if (!ok)
                    {
                        bad++;
                        var T = (double[])fBuilt.GetValue(x); var A = (double[])fMorphA.GetValue(x);
                        var pb = (double[])fPendB.GetValue(x); var d = (bool[])fDirty.GetValue(x);
                        var gd = typeof(GrowingPlant).GetField("growDir", BindingFlags.Instance | BindingFlags.NonPublic);
                        var ma = typeof(GrowingPlant).GetField("movedAt", BindingFlags.Instance | BindingFlags.NonPublic);
                        var la = typeof(GrowingPlant).GetField("lastAge", BindingFlags.Instance | BindingFlags.NonPublic);
                        sb.Append($"  ✘ {x.Mode} seed {x.seed} рост {x.Growth:R} возраст {x.AgeDays:R} LOD камеры {x.LodForCamera(cam)}, сборок за 300 кадров {rb}; " +
                                  $"growDir {gd?.GetValue(x)} movedAt {ma?.GetValue(x)} now {Time.unscaledTime} lastAge {la?.GetValue(x)} paused {x.IsGrowthPaused}\n");
                        for (int l = 0; l < 4; l++) sb.Append($"     LOD{l}: built {T[l]:R} morphA {A[l]:R} pendB {pb[l]:R} dirty {d[l]} Δ {T[l] - x.AgeDays:R}\n");
                    }
                    else sb.Append($"  ✔ {x.Mode} seed {x.seed} рост {x.Growth:0.####}: точно за {f} кадров\n");
                    Destroy(x);
                }
            }
            catch (Exception e) { sb.Append("  исключение: ").Append(e).Append('\n'); }
            finally
            {
                foreach (var g in made) if (g) Object.Destroy(g);
                made.Clear();
                Frames(1);
                foreach (var g in hidden) if (g) g.SetActive(true);
                cam.transform.SetPositionAndRotation(camPos, camRot);
                EditorApplication.isPaused = wasPaused;
            }
            Harness.Append("result.log", sb.ToString());
            return $"{bad} of {n} not settled";
        }

        // ---------- 1. создание из кода ----------
        static void Create(PlantSpecies s)
        {
            log.Append("1. Создание из кода\n");
            var p = New(s, 7, 0.4f, GrowthMode.External, 3);
            int inits = 0;
            p.Initialized += _ => inits++;
            int lod = p.LodForCamera(cam);
            Check(p.Instance != null && p.LodGroup && p.GetComponentsInChildren<MeshRenderer>(true).Length == 4,
                "вид собран, LODGroup и 4 уровня настроены сами");
            Check(p.GetMesh(lod) && p.GetMesh(lod).vertexCount > 0, $"видимый уровень LOD{lod} построен сразу, в Create", $"{p.Triangles(lod)} треуг.");
            Check(p.GetComponentsInChildren<MeshRenderer>(true).All(r => r.sharedMaterial), "материалы назначены");
            Check(p.Growth == 0.4f && p.Mode == GrowthMode.External && p.seed == 7, "рост, зерно и режим заданы");
            Frames(2);
            Check(inits == 1 && p.IsInitialized, "Initialized пришло один раз", $"{inits}");
        }

        // ---------- 2–3. одинаковые и разные зёрна ----------
        static void Identity(PlantSpecies s)
        {
            log.Append("2–3. Одинаковые экземпляры, разные зёрна\n");
            var later = new List<GrowingPlant>();
            var a = New(s, 42, 0.6f, GrowthMode.External, 3, -1f, 0);
            for (int i = 0; i < 5; i++) later.Add(New(s, 100 + i, 0.3f + 0.1f * i, GrowthMode.External, 6, -3 + 1.5f * i));   // другие растения между ними
            var b = New(s, 42, 0.6f, GrowthMode.External, 3, 1f, 137);
            var c = New(s, 43, 0.6f, GrowthMode.External, 3, 2.5f);
            Check(Settle(a, b, c), "растения доведены до точной формы");
            Check(Enumerable.Range(0, 4).All(l => BakeHash(a, l) == BakeHash(b, l)), "одинаковые вид, зерно и рост — одинаковые меши всех 4 уровней",
                "другое место, поворот и порядок создания");
            int la = a.LodForCamera(cam), lb = b.LodForCamera(cam);
            Check(Hash(a.GetMesh(la)) == BakeHash(b, la) && Hash(b.GetMesh(lb)) == BakeHash(a, lb), $"показанные меши совпадают (LOD{la} и LOD{lb})");
            Check(Hash(a.GetMesh(la)) == BakeHash(a, la), "показанный меш = BakeLod того же уровня");
            Check(BakeHash(a, 0) != BakeHash(c, 0), "другое зерно — другая форма");
            foreach (var p in later) Destroy(p);
        }

        // ---------- 4. создание на произвольной стадии ----------
        static void AtStage(PlantSpecies s)
        {
            log.Append("4. Создание на стадии\n");
            var probe = New(s, 42, 0, GrowthMode.External, 3);
            double days = probe.GrowthDuration;
            Destroy(probe);
            foreach (var g in new[] { 0f, 0.13f, 0.6f, 0.87f, 1f })
            {
                var byAge = GrowingPlant.CreateAtAge(s, 42, g * days, GrowthMode.External, Spot(3, 0), Quaternion.identity);
                made.Add(byAge.gameObject);
                var byGrowth = New(s, 42, g, GrowthMode.External, 3, 1);
                var bySet = New(s, 42, 0.95f, GrowthMode.External, 3, 2);
                bySet.SetAge(g * days, immediate: true);
                Settle(byAge, byGrowth, bySet);
                bool same = Enumerable.Range(0, 4).All(l => BakeHash(byAge, l) == BakeHash(byGrowth, l) && BakeHash(byAge, l) == BakeHash(bySet, l));
                int lod = byAge.LodForCamera(cam);
                Check(Math.Abs(byAge.Growth - g) < 1e-6 && Math.Abs(byAge.AgeDays - g * days) < 1e-4 * days && same
                      && Hash(byAge.GetMesh(lod)) == BakeHash(bySet, lod),
                    $"рост {g:0.##}: CreateAtAge = Create(growth) = SetAge(immediate)", $"возраст {byAge.AgeDays:0.##} из {days:0.##} дн, LOD{lod} {byAge.Triangles(lod)} треуг.");
                Destroy(byAge); Destroy(byGrowth); Destroy(bySet);
            }
        }

        // ---------- 5–6. внешнее управление ----------
        static void External(PlantSpecies s)
        {
            log.Append("5–6. Внешнее управление возрастом\n");
            var e = New(s, 9, 0.3f, GrowthMode.External, 3);
            Frames(150);
            Check(e.Growth == 0.3f, "External: за 150 кадров (3 с) возраст сам не изменился", $"{e.Growth}");
            Destroy(e);

            // плавный внешний рост 0.2 → 0.6 за 600 кадров, возраст задаётся каждый кадр; затем то же самое в режиме Auto
            var x = New(s, 5, 0.2f, GrowthMode.External, 3, -0.8f);
            var u = New(s, 5, 0.2f, GrowthMode.Auto, 3, 0.8f);
            const int N = 600;
            double days = x.GrowthDuration, tol = Tolerance(x);
            u.daysPerSecond = (float)(0.4 * days / (N * 0.02));
            u.PauseGrowth();
            Check(Settle(x, u), "оба растения доведены точно");
            int rx = 0, ru = 0;
            x.Rebuilt += () => rx++;
            u.Rebuilt += () => ru++;
            int m0 = GrowingPlant.MorphStats.ok;
            int notCur = 0;
            double worst = 0;
            for (int i = 1; i <= N; i++)
            {
                x.SetAge((0.2 + 0.4 * i / N) * days);
                Frames(1);
                double st = Stale(x, x.LodForCamera(cam));
                if (st > 1e-9) notCur++;
                worst = Math.Max(worst, st);
            }
            int bx = GrowingPlant.MorphStats.ok - m0 + rx;
            Check(Math.Abs(x.Growth - 0.6f) < 1e-5, "SetAge каждый кадр: возраст точно тот, что задан", $"{x.Growth:0.#####}");
            Settle(x);
            m0 = GrowingPlant.MorphStats.ok; ru = 0;
            u.ResumeGrowth();
            Frames(N);
            u.PauseGrowth();
            int bu = GrowingPlant.MorphStats.ok - m0 + ru;
            Check(bx < N / 2, "частые изменения возраста не пересобирают меш каждый кадр",
                $"External: {bx} сборок всех 4 уровней за {N} кадров ({(double)bx / N:0.##} за кадр, пары форм + прямые); Auto с той же скоростью: {bu}");
            Check(bx <= bu * 1.5 + 4, "External стоит не дороже Auto");
            Check(worst <= tol, "видимый уровень каждый кадр на текущем возрасте (в пределах допуска очереди)",
                $"кадров с отставанием {notCur} из {N}, макс. {worst / days * 100:0.###}% роста, допуск {tol / days * 100:0.###}%");

            // ступенями: возраст раз в 15 кадров (≈4 раза в секунду)
            rx = 0;
            m0 = GrowingPlant.MorphStats.ok;
            for (int i = 1; i <= 300; i++)
            {
                if (i % 15 == 0) x.AdvanceAge(0.002 * days);
                Frames(1);
            }
            bx = GrowingPlant.MorphStats.ok - m0 + rx;
            Check(Math.Abs(x.Growth - 0.64f) < 1e-4, "AdvanceAge ступенями: возраст сложился точно", $"{x.Growth:0.#####}");
            Check(bx < 60, "ступени 4 раза в секунду: сборок умеренно", $"{bx} за 300 кадров (20 ступеней)");
            Check(Settle(x), "после остановки меш доводится точно (без второй формы)");
            Destroy(x); Destroy(u);
        }

        // ---------- 7. пауза и продолжение роста ----------
        static void Auto(PlantSpecies s)
        {
            log.Append("7. Пауза и продолжение\n");
            var u = New(s, 9, 0.1f, GrowthMode.Auto, 3);
            u.daysPerSecond = (float)(u.GrowthDuration / 10);
            Frames(25);
            float g1 = u.Growth;
            Check(g1 > 0.1f, "Auto растёт сам", $"0.1 → {g1:0.####}");
            u.PauseGrowth();
            float g2 = u.Growth;
            Frames(50);
            Check(u.IsGrowthPaused && u.Growth == g2, "PauseGrowth: рост стоит");
            Check(Settle(u), "на паузе меш доводится точно");
            u.ResumeGrowth();
            Frames(25);
            Check(!u.IsGrowthPaused && u.Growth > g2, "ResumeGrowth: растёт дальше", $"{g2:0.####} → {u.Growth:0.####}");
            u.Mode = GrowthMode.External;
            float g3 = u.Growth;
            Frames(25);
            Check(u.Growth == g3, "переключение в External останавливает собственный рост");
            Destroy(u);
        }

        // ---------- 8–10. сохранение, восстановление, смена уровней ----------
        static void SaveRestore(PlantSpecies s)
        {
            log.Append("8–10. Состояние, восстановление, смена уровней во время роста\n");
            var o = New(s, 77, 0.05f, GrowthMode.Auto, 3);
            o.daysPerSecond = (float)(o.GrowthDuration / 8);
            var seen = new HashSet<int>();
            int notCur = 0, frames = 0;
            double worst = 0;
            for (int i = 0; i < 300; i++)
            {
                o.transform.position = Spot(2.5f + 40f * Mathf.PingPong(i / 60f, 1f), 0);   // отъезжает и возвращается: уровни меняются
                Frames(1);
                int l = o.LodForCamera(cam);
                seen.Add(l);
                double st = Stale(o, l);
                frames++;
                if (st > 1e-9) notCur++;
                worst = Math.Max(worst, st);
            }
            o.PauseGrowth();
            o.transform.position = Spot(3, 0);
            Check(seen.Count >= 3, "уровни менялись во время роста", "были " + string.Join(",", seen.OrderBy(x => x).Select(x => "LOD" + x)));
            double tol = Tolerance(o);
            Check(worst <= tol, "уровень, выбранный камерой, каждый кадр собран на текущий возраст (в пределах допуска очереди)",
                $"кадров с отставанием {notCur} из {frames}, макс. {worst / o.GrowthDuration * 100:0.###}% роста, допуск {tol / o.GrowthDuration * 100:0.###}%");
            Check(Settle(o), "оригинал остановлен и доведён точно");

            var st0 = o.GetState();
            string json = JsonUtility.ToJson(st0);
            var st1 = JsonUtility.FromJson<PlantState>(json);
            st1.species = null;                      // как после чтения с диска: вид игра находит сама
            var sp = presets.First(p => p.name == st1.speciesName);
            Check(st1.format == PlantState.CurrentFormat && st1.MatchesSpecies(sp) && st1.generator == Builder.GeneratorVersion,
                "состояние: JSON туда-обратно, вид найден по имени, отпечаток и версия генератора совпали", json.Length + " байт");
            var r = GrowingPlant.Create(st1, Spot(3, 1.5f), Quaternion.Euler(0, 200, 0), null, sp);
            made.Add(r.gameObject);
            Check(r.Growth == o.Growth && r.seed == o.seed && r.Mode == o.Mode && r.IsGrowthPaused && r.species == sp,
                "Create(state): состояние восстановлено", st1.ToString());
            Settle(r);
            Check(Enumerable.Range(0, 4).All(l => BakeHash(r, l) == BakeHash(o, l)), "восстановленное = оригинал: меши всех 4 уровней");
            int lo = o.LodForCamera(cam), lr = r.LodForCamera(cam);
            Check(Hash(o.GetMesh(lo)) == BakeHash(r, lo) && Hash(r.GetMesh(lr)) == BakeHash(o, lr),
                $"показанный меш оригинала (рос постепенно, менял уровни) = меш восстановленного (LOD{lo}, LOD{lr})");

            var q = New(s, 1, 0.9f, GrowthMode.External, 3, -1.5f);
            Frames(2);
            q.ApplyState(st1, sp);
            Check(q.Growth == o.Growth && q.seed == o.seed && Exact(q, q.LodForCamera(cam)), "ApplyState в другое растение: сразу и точно");
            int lq = q.LodForCamera(cam);
            Check(Enumerable.Range(0, 4).All(l => BakeHash(q, l) == BakeHash(o, l)) && Hash(q.GetMesh(lq)) == BakeHash(o, lq),
                "ApplyState: та же форма");
            Destroy(o); Destroy(r); Destroy(q);
        }

        // ---------- 11. перезапуск роста без устаревшей геометрии ----------
        static void Restart(PlantSpecies s)
        {
            log.Append("11. Перезапуск роста\n");
            var w = New(s, 3, 1f, GrowthMode.External, 3);
            Settle(w);
            w.SetGrowth(0f, immediate: true);
            int l = w.LodForCamera(cam);
            Check(Exact(w, l), $"SetGrowth(0, immediate): уровень, который выберет камера (LOD{l}), сразу точный на 0");
            Check(NoOldForm(w), "ни один уровень не хранит взрослую форму");

            w.SetGrowth(1f, immediate: true);
            Settle(w);
            w.SetGrowth(0f);
            Frames(1);
            l = w.LodForCamera(cam);
            Check(Stale(w, l) <= 1e-9, $"SetGrowth(0) без immediate: через кадр видимый уровень (LOD{l}) уже на 0");

            w.SetGrowth(1f, immediate: true);
            Settle(w);
            w.Mode = GrowthMode.Auto;
            w.daysPerSecond = (float)(w.GrowthDuration / 5);
            w.Growth = 0f;
            Frames(1);
            l = w.LodForCamera(cam);
            bool cur = Stale(w, l) <= 1e-9;
            Frames(20);
            Check(cur && w.Growth > 0f && w.Growth < 0.2f, "Auto: рост с нуля заново, через кадр видимый уровень на новом возрасте", $"{w.Growth:0.###}");
            Destroy(w);
        }

        // ---------- события ----------
        static void Events(PlantSpecies s)
        {
            log.Append("События\n");
            var p = New(s, 21, 0.2f, GrowthMode.External, 3);
            int ini = 0, sc = 0, full = 0, ready = 0;
            p.Initialized += _ => ini++;
            p.StateChanged += _ => sc++;
            p.FullyGrown += _ => full++;
            p.GeometryReady += _ => ready++;
            Frames(2);
            Check(ini == 1 && sc == 0 && full == 0 && ready == 0, "после создания: только Initialized", $"{ini}/{sc}/{full}/{ready}");
            p.SetAge(p.AgeDays);
            p.SetGrowth(0.2f);
            Check(sc == 0, "тот же возраст ещё раз — события нет");
            p.SetGrowth(0.55f);
            Check(sc == 1 && ready == 0, "SetGrowth: StateChanged сразу, GeometryReady ещё нет");
            Frames(3);
            Check(ready == 1, "GeometryReady пришло после пересборки — один раз", $"{ready}");
            p.SetGrowth(0.5501f);
            Frames(2);
            Check(sc == 2 && ready == 1, "шаг внутри плавного перехода: StateChanged есть, пересборка не нужна — GeometryReady нет", $"{sc}/{ready}");
            p.SetGrowth(1f, immediate: true);
            Check(full == 1 && sc == 3 && ready == 2, "SetGrowth(1, immediate): FullyGrown, StateChanged и GeometryReady сразу", $"{full}/{sc}/{ready}");
            p.SetGrowth(1f);
            Check(full == 1 && sc == 3, "снова 1 — без событий");
            p.SetGrowth(0.3f, immediate: true);
            p.SetGrowth(1f, immediate: true);
            Check(full == 2, "снова дорос до 1 — FullyGrown ещё раз");
            int sc0 = sc, r0 = ready;
            p.ApplyState(p.GetState());
            Check(sc == sc0 && ready == r0 + 1, "ApplyState того же состояния: StateChanged нет, GeometryReady есть (форма собрана заново)", $"{sc - sc0}/{ready - r0}");
            p.Mode = GrowthMode.Auto;
            p.daysPerSecond = (float)(p.GrowthDuration / 2);
            p.SetGrowth(0.9f, immediate: true);
            int f0 = full; sc0 = sc;
            Frames(20);
            Check(full == f0 + 1 && sc == sc0, "Auto дорос до 1: FullyGrown один раз, StateChanged от собственного роста нет", $"{full - f0}/{sc - sc0}");
            Destroy(p);
        }

        // ---------- 7*. что есть у растения ----------
        static void Census()
        {
            log.Append("Развитие (GetDevelopment)\n");
            foreach (var s in presets)
            {
                var p = New(s, 4, 0f, GrowthMode.External, 3);
                var d0 = p.GetDevelopment();
                p.SetGrowth(0.5f);
                var d5 = p.GetDevelopment();
                p.SetGrowth(1f);
                var d1 = p.GetDevelopment();
                Check(d0.growth == 0 && !d0.IsFullyGrown && d0.flowers == 0 && d0.fruits == 0 && d1.IsFullyGrown && Math.Abs(d1.ageDays - d1.durationDays) < 1e-9,
                    s.name, $"0.5: {d5}; 1: {d1}");
                Destroy(p);
            }
        }

        // ---------- примеры из документации (Samples~/GameApi, копия в Assets/PFDev/Examples) ----------
        static void Examples(PlantSpecies s)
        {
            log.Append("Примеры из документации\n");
            var t = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("PlantForge.Samples.PlantApiExamples")).FirstOrDefault(x => x != null);
            Check(t != null, "PlantApiExamples собран");
            if (t == null) return;
            var go = new GameObject("API examples");
            made.Add(go);
            var ex = go.AddComponent(t);
            t.GetField("species").SetValue(ex, s);
            object Call(string m, params object[] a) => t.GetMethod(m).Invoke(ex, a);
            GrowingPlant Keep(object o) { var p = (GrowingPlant)o; made.Add(p.gameObject); return p; }
            var p1 = Keep(Call("Plant", Spot(3, -1)));
            var p2 = Keep(Call("PlantRandom", Spot(3, 0)));
            var p3 = Keep(Call("PlantAt", Spot(3, 1), 10.0));
            Call("Watch", p1);
            Call("SetStage", p1);
            Call("OnGameHoursPassed", 36f);
            double days = p3.GrowthDuration;
            Check(Math.Abs(p1.AgeDays - 1.5) < 1e-3 && Math.Abs(p2.AgeDays - 1.5) < 1e-3 && Math.Abs(p3.AgeDays - Math.Min(days, 11.5)) < 1e-3,
                "Plant, PlantRandom, PlantAt, SetStage, OnGameHoursPassed(36 ч)", $"{p1.AgeDays:0.###} / {p2.AgeDays:0.###} / {p3.AgeDays:0.###} дн");
            string json = (string)Call("Save", p3);
            var p4 = Keep(Call("Load", json, Spot(3, 2), Quaternion.identity));
            Call("Restore", p2, json);
            Check(Settle(p2, p3, p4) && Enumerable.Range(0, 4).All(l => BakeHash(p4, l) == BakeHash(p3, l) && BakeHash(p2, l) == BakeHash(p3, l)),
                "Save → Load и Restore: та же форма", json.Length + " байт JSON");
            Call("LetItGrow", p1, 5f);
            Call("Pause", p1, true);
            Call("Pause", p1, false);
            Call("TakeControl", p1);
            Check(p1.Mode == GrowthMode.External && !p1.IsGrowthPaused, "LetItGrow, Pause, TakeControl");
            var d = (PlantDevelopment)Call("Inspect", p3);
            Check(Math.Abs(d.ageDays - p3.AgeDays) < 1e-9, "Inspect", d.ToString());
        }

        // ---------- 12. все пресеты ----------
        static void Preset(PlantSpecies s)
        {
            var a = New(s, 11, 0.5f, GrowthMode.External, 4, -1);
            var b = New(s, 11, 0.5f, GrowthMode.External, 4, 1, 90);
            var c = New(s, 12, 0.5f, GrowthMode.External, 4, 2.5f);
            bool settled = Settle(a, b, c);
            var st = JsonUtility.FromJson<PlantState>(JsonUtility.ToJson(a.GetState()));
            st.species = null;
            var r = GrowingPlant.Create(st, Spot(4, -2.5f), Quaternion.identity, null, s);
            made.Add(r.gameObject);
            Settle(r);
            bool same = Enumerable.Range(0, 4).All(l => BakeHash(a, l) == BakeHash(b, l) && BakeHash(a, l) == BakeHash(r, l));
            int la = a.LodForCamera(cam), lr = r.LodForCamera(cam);
            bool shown = Hash(a.GetMesh(la)) == BakeHash(r, la) && Hash(r.GetMesh(lr)) == BakeHash(a, lr);
            bool differs = BakeHash(a, 0) != BakeHash(c, 0);
            string tris = string.Join("/", Enumerable.Range(0, 4).Select(l => { var m = a.BakeLod(l); int t = m ? m.triangles.Length / 3 : 0; Object.DestroyImmediate(m); return t; }));
            a.SetGrowth(1f, immediate: true);
            bool full = a.GetMesh(a.LodForCamera(cam)).vertexCount > 0;
            string hashes = string.Join(" ", Enumerable.Range(0, 4).Select(l => BakeHash(b, l).ToString("x16")));
            Check(settled && same && shown && differs && full, "12. " + s.name,
                $"тот же = копия = из JSON; другое зерно отличается; треуг. LOD0–3 при 50 %: {tris}; вид {PlantState.HashOf(s)} · LOD0–3: {hashes}");
            Destroy(a); Destroy(b); Destroy(c); Destroy(r);
        }

        // ---------- запекание в префаб берёт ту же форму ----------
        static void Bake(PlantSpecies s)
        {
            log.Append("Запекание в префаб\n");
            var p = New(s, 11, 0.5f, GrowthMode.External, 3);
            var prefab = PlantForge.Editor.PlantBaker.Bake(s.Species, s.name + " (проверка API)", 11, 0.5, p.CurrentEnv());
            bool same = prefab;
            string meshPath = null;
            for (int l = 0; l < 4 && prefab; l++)
            {
                var child = prefab.transform.Find("LOD" + l);
                var m = child ? child.GetComponent<MeshFilter>().sharedMesh : null;
                if (m && meshPath == null) meshPath = AssetDatabase.GetAssetPath(m);
                same &= m && Hash(m) == BakeHash(p, l);
            }
            Check(same, "префаб запекается, его меши = меши растения с тем же видом, зерном и ростом (все 4 уровня)");
            if (prefab) AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(prefab));
            if (!string.IsNullOrEmpty(meshPath)) AssetDatabase.DeleteAsset(meshPath);
            Destroy(p);
        }

        // ---------- сколько стоят вызовы (для отчёта, не проверка) ----------
        static void Timings(PlantSpecies s)
        {
            var sw = new System.Diagnostics.Stopwatch();
            Destroy(New(s, 1, 0.5f, GrowthMode.External, 3));   // прогрев
            Frames(1);
            const int n = 10;
            double create = 0, imm = 0, apply = 0, state = 0, census = 0, setAge = 0;
            int lod = 0;
            for (int i = 0; i < n; i++)
            {
                sw.Restart();
                var p = GrowingPlant.Create(s, 100 + i, 0.5f, GrowthMode.External, Spot(3, 0), Quaternion.identity);
                sw.Stop(); create += sw.Elapsed.TotalMilliseconds;
                made.Add(p.gameObject);
                lod = p.LodForCamera(cam);
                sw.Restart(); var st = p.GetState(); sw.Stop(); state += sw.Elapsed.TotalMilliseconds;
                sw.Restart(); p.SetAge(p.AgeDays * 1.01); sw.Stop(); setAge += sw.Elapsed.TotalMilliseconds;
                sw.Restart(); p.SetGrowth(0.9f, immediate: true); sw.Stop(); imm += sw.Elapsed.TotalMilliseconds;
                sw.Restart(); p.ApplyState(st); sw.Stop(); apply += sw.Elapsed.TotalMilliseconds;
                sw.Restart(); p.GetDevelopment(); sw.Stop(); census += sw.Elapsed.TotalMilliseconds;
                Destroy(p);
            }
            Frames(1);
            log.Append($"Время вызовов, {s.name} в 3 м от камеры (LOD{lod}), среднее из {n}, мс: Create {create / n:F2} · SetAge {setAge / n:F4} · " +
                       $"SetGrowth(immediate) {imm / n:F2} · ApplyState {apply / n:F2} · GetState {state / n:F3} · GetDevelopment {census / n:F3}\n");
        }

        // ---------- помощники ----------
        static PlantSpecies Preset(string name) => presets.First(s => s.name == name);
        static Vector3 Spot(float dist, float side) => Origin + new Vector3(side, 0, dist);

        static GrowingPlant New(PlantSpecies s, int seed, float growth, GrowthMode mode, float dist, float side = 0, float yaw = 0)
        {
            var p = GrowingPlant.Create(s, seed, growth, mode, Spot(dist, side), Quaternion.Euler(0, yaw, 0));
            made.Add(p.gameObject);
            return p;
        }

        static void Destroy(GrowingPlant p) { if (p) { made.Remove(p.gameObject); Object.Destroy(p.gameObject); } }

        static void Frames(int n) { for (int i = 0; i < n; i++) EditorApplication.Step(); }

        /// <summary>Допуск очереди: уровень, на который переходит камера, пересобирается сразу, если отстал больше чем на 0,35 шага
        /// (шаг до 6 × rebuildStep роста у мелких на экране растений).</summary>
        static double Tolerance(GrowingPlant p) => 0.35 * 6 * p.rebuildStep * p.GrowthDuration + 1e-9;

        static double Stale(GrowingPlant p, int lod) => (double)mStale.Invoke(p, new object[] { lod, p.AgeDays });

        /// <summary>Уровень собран точно на текущий возраст: без второй формы и без ждущей пары.</summary>
        static bool Exact(GrowingPlant p, int lod)
        {
            var T = (double[])fBuilt.GetValue(p); var a = (double[])fMorphA.GetValue(p);
            var pb = (double[])fPendB.GetValue(p); var d = (bool[])fDirty.GetValue(p);
            return !d[lod] && Math.Abs(T[lod] - p.AgeDays) < 1e-9 && double.IsNaN(a[lod]) && double.IsNaN(pb[lod]);
        }

        static bool NoOldForm(GrowingPlant p)
        {
            var T = (double[])fBuilt.GetValue(p); var d = (bool[])fDirty.GetValue(p);
            for (int l = 0; l < 4; l++)
                if (p.GetMesh(l) && p.GetMesh(l).vertexCount > 0 && (d[l] || Math.Abs(T[l] - p.AgeDays) > 1e-9)) return false;
            return true;
        }

        /// <summary>Кадры, пока уровень, выбранный камерой, не станет точным у всех (рост стоит ≥ 0,5 с).</summary>
        static bool Settle(params GrowingPlant[] ps)
        {
            for (int i = 0; i < 2500; i++)
            {
                if (ps.All(p => Exact(p, p.LodForCamera(cam)))) return true;
                Frames(1);
            }
            return false;
        }

        static ulong BakeHash(GrowingPlant p, int lod)
        {
            var m = p.BakeLod(lod);
            ulong h = Hash(m);
            if (m) Object.DestroyImmediate(m);
            return h;
        }

        static readonly List<Vector4> uv = new List<Vector4>();
        static ulong Hash(Mesh m)
        {
            if (!m || m.vertexCount == 0) return 0;
            ulong h = 14695981039346656037UL;
            void Mix(int v) { unchecked { h ^= (uint)v; h *= 1099511628211UL; } }
            void V3(Vector3 v) { Mix(BitConverter.SingleToInt32Bits(v.x)); Mix(BitConverter.SingleToInt32Bits(v.y)); Mix(BitConverter.SingleToInt32Bits(v.z)); }
            Mix(m.vertexCount);
            foreach (var v in m.vertices) V3(v);
            foreach (var v in m.normals) V3(v);
            foreach (var c in m.colors32) Mix(c.r | c.g << 8 | c.b << 16 | c.a << 24);
            for (int ch = 0; ch < 8; ch++)
            {
                if (!m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch)) continue;
                Mix(100 + ch);
                m.GetUVs(ch, uv);
                foreach (var v in uv) { V3(v); Mix(BitConverter.SingleToInt32Bits(v.w)); }
            }
            foreach (var i in m.triangles) Mix(i);
            return h;
        }

        static void Check(bool ok, string what, string detail = null)
        {
            if (ok) pass++; else fail++;
            log.Append(ok ? "  ✔ " : "  ✘ ").Append(what);
            if (!string.IsNullOrEmpty(detail)) log.Append(" — ").Append(detail);
            log.Append('\n');
        }
    }
}
