// Плавность роста в игре: каждый кадр — высота того, что видно на экране, и пересборки; кадры для ролика.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using PlantForge;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PFDev
{
    public static class GrowTest
    {
        sealed class Track
        {
            public GrowingPlant p;
            public string name;
            public int rebuilds;
            public Action onRebuilt;
            public readonly List<float> t = new List<float>(), g = new List<float>(), h = new List<float>();
            public readonly List<int> lod = new List<int>(), reb = new List<int>(), cur = new List<int>();
            public readonly List<float> T = new List<float>(), a0 = new List<float>(), sy = new List<float>(), age = new List<float>();
            public readonly List<bool> vis = new List<bool>();
        }

        static readonly List<Track> tracks = new List<Track>();
        const BindingFlags NP = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo fBuilt = typeof(GrowingPlant).GetField("builtAge", NP), fDisp = typeof(GrowingPlant).GetField("dispAge", NP), fCur = typeof(GrowingPlant).GetField("lastCur", NP);
        static readonly MethodInfo mShown = typeof(GrowingPlant).GetMethod("ShownExtent", NP);
        static readonly List<float> frameMs = new List<float>();
        static float t0, duration, shotEvery, nextShot, lastReal;
        static int shots;
        static bool running, capturing;
        static string dir;

        /// <summary>Включить/выключить досчёт роста между пересборками (для сравнения).</summary>
        public static string Smooth(bool on)
        {
            var f = typeof(GrowingPlant).GetField("interpolate", BindingFlags.Static | BindingFlags.NonPublic);
            if (f == null) return "no field";
            f.SetValue(null, on);
            return "interpolate=" + on;
        }

        /// <summary>Плавный рост по вершинам (две формы в меше) — включить/выключить (выключен — старое растяжение уровня).</summary>
        public static string Morph(bool on)
        {
            var f = typeof(GrowingPlant).GetField("morphing", BindingFlags.Static | BindingFlags.NonPublic);
            if (f == null) return "no field";
            f.SetValue(null, on);
            return "morphing=" + on + "; stats " + GrowingPlant.MorphStats;
        }

        /// <summary>Сила ветра во всей сцене (0 — тихо, для замеров).</summary>
        public static string Wind(float strength)
        {
            int n = 0;
            foreach (var w in Object.FindObjectsByType<PlantForgeWind>()) { w.strength = strength; n++; }
            return $"wind={strength} ({n})";
        }

        /// <summary>Шаг пересборки у всех растений сцены.</summary>
        public static string Step(float step)
        {
            int n = 0;
            foreach (var p in Object.FindObjectsByType<GrowingPlant>()) { p.rebuildStep = step; n++; }
            return $"rebuildStep={step} for {n}";
        }

        /// <summary>Замеры в Play Mode: seconds — сколько, every — кадр для ролика раз в столько секунд (0 — без кадров), filter — части имён через запятую (* — все).</summary>
        public static string Run(float seconds, float every, string filter) => Run(seconds, every, filter, false);

        /// <summary>То же, restart — все растения снова с семечка.</summary>
        public static string Run(float seconds, float every, string filter, bool restart)
        {
            if (!EditorApplication.isPlaying) return "not playing";
            Stop();
            foreach (var p in Object.FindObjectsByType<GrowingPlant>())
            {
                if (restart) p.growth = p.startGrowth;
                if (filter != "*" && !filter.Split(',').Any(f => p.name.Contains(f))) continue;
                var tr = new Track { p = p, name = p.name + "#" + p.seed };
                tr.onRebuilt = () => tr.rebuilds++;
                p.Rebuilt += tr.onRebuilt;
                tracks.Add(tr);
            }
            // камера неподвижно на месте игрока (кто-то может ходить в это время)
            var camR = Camera.main;
            if (camR)
            {
                foreach (var b in camR.GetComponentsInParent<Behaviour>())
                    if (b.GetType().Name == "FirstPersonController") { b.enabled = false; pausedController = b; }
                camR.transform.SetPositionAndRotation(new Vector3(0, 1.68f, 8.2f), Quaternion.Euler(8, 180, 0));
            }
            t0 = Time.time; duration = seconds; shotEvery = every; nextShot = 0; shots = 0;
            lastReal = Time.realtimeSinceStartup; frameMs.Clear();
            dir = Path.Combine(Harness.Root, "shots", "grow");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            PlayerSettings.runInBackground = true;
            Application.runInBackground = true;
            running = true;
            RenderPipelineManager.endContextRendering += OnRendered;
            EditorApplication.update += Tick;
            return $"tracking {tracks.Count} plants for {seconds}s";
        }

        static Behaviour pausedController;
        static string filmDir;
        static float filmEnd, filmEvery, filmNext;
        static int filmN;

        /// <summary>Ролик роста: камера игрока ставится в (x,y,z) и смотрит на (tx,ty,tz), все растения снова с семечка
        /// со скоростью speed дней в секунду, кадры fps раз в секунду seconds секунд — в PFDev/shots/film.</summary>
        public static string Film(float x, float y, float z, float tx, float ty, float tz, float seconds, float fps, float speed)
        {
            if (!EditorApplication.isPlaying) return "not playing";
            var cam = Camera.main;
            if (!cam) return "no camera";
            foreach (var b in cam.GetComponentsInParent<Behaviour>())
                if (b.GetType().Name == "FirstPersonController") { b.enabled = false; pausedController = b; }
            cam.transform.position = new Vector3(x, y, z);
            cam.transform.LookAt(new Vector3(tx, ty, tz));
            cam.fieldOfView = 50;
            int n = 0;
            foreach (var p in Object.FindObjectsByType<GrowingPlant>()) { p.daysPerSecond = speed; p.growth = p.startGrowth; n++; }
            filmDir = Path.Combine(Harness.Root, "shots", "film");
            if (Directory.Exists(filmDir)) Directory.Delete(filmDir, true);
            Directory.CreateDirectory(filmDir);
            PlayerSettings.runInBackground = true;
            Application.runInBackground = true;
            filmEnd = Time.time + seconds; filmEvery = 1f / Mathf.Max(1, fps); filmNext = Time.time; filmN = 0;
            EditorApplication.update -= FilmTick;
            EditorApplication.update += FilmTick;
            return $"filming {n} plants, {seconds}s at {fps} fps";
        }

        static void FilmTick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= FilmTick; return; }
            if (Time.time >= filmNext)
            {
                filmNext += filmEvery;
                if (Time.time - filmNext > filmEvery * 3) filmNext = Time.time + filmEvery;   // отстали — не наверстывать пачкой
                Capture(Path.Combine(filmDir, $"f{filmN++:0000}.jpg"));
            }
            if (Time.time >= filmEnd)
            {
                EditorApplication.update -= FilmTick;
                if (pausedController) pausedController.enabled = true;
                Harness.Append("result.log", $"FILM done: {filmN} frames in {filmDir}");
            }
        }

        static void Stop()
        {
            RenderPipelineManager.endContextRendering -= OnRendered;
            EditorApplication.update -= Tick;
            foreach (var tr in tracks) if (tr.p) tr.p.Rebuilt -= tr.onRebuilt;
            tracks.Clear();
            running = false;
        }

        static void OnRendered(ScriptableRenderContext ctx, List<Camera> cams)
        {
            var cam = Camera.main;
            if (!running || capturing || !cam || !cams.Contains(cam)) return;
            float now = Time.realtimeSinceStartup;
            frameMs.Add((now - lastReal) * 1000f);
            lastReal = now;
            float t = Time.time - t0;
            foreach (var tr in tracks)
            {
                if (!tr.p) continue;
                // уровень, который Unity нарисовала в этом кадре (при переходе — тот, что выбрала бы камера)
                int calc = tr.p.LodForCamera(cam), lod = -1;
                for (int i = 0; i < 4; i++)
                {
                    var c = tr.p.transform.Find("LOD" + i);
                    var r = c ? c.GetComponent<MeshRenderer>() : null;
                    if (r && r.isVisible && (lod < 0 || i == calc)) lod = i;
                }
                bool seen = lod >= 0;
                if (lod < 0) lod = calc;
                var child = tr.p.transform.Find("LOD" + lod);
                var mr = child ? child.GetComponent<MeshRenderer>() : null;
                var mf = child ? child.GetComponent<MeshFilter>() : null;
                float h = 0;
                // видимая высота уровня: у меша с двумя формами — между ними по доле перехода, у обычного — с растяжением
                if (mr && mf && mf.sharedMesh && mf.sharedMesh.vertexCount > 0)
                    h = mShown != null ? ((Vector3)mShown.Invoke(tr.p, new object[] { lod, tr.p.AgeDays })).y * tr.p.transform.lossyScale.y
                                       : mr.bounds.max.y - tr.p.transform.position.y;
                tr.t.Add(t); tr.g.Add(tr.p.growth); tr.lod.Add(lod); tr.h.Add(h); tr.reb.Add(tr.rebuilds); tr.vis.Add(seen);
                var built = fBuilt?.GetValue(tr.p) as double[];
                var disp = fDisp?.GetValue(tr.p) as double[];
                tr.cur.Add(fCur != null ? (int)fCur.GetValue(tr.p) : -9);
                tr.T.Add(built != null ? (float)built[lod] : -1); tr.a0.Add(disp != null ? (float)disp[lod] : -1);
                tr.sy.Add(child ? child.localScale.y : 0); tr.age.Add((float)tr.p.AgeDays);
            }
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { Finish("stopped early"); return; }
            float t = Time.time - t0;
            if (shotEvery > 0 && t >= nextShot)
            {
                nextShot += shotEvery;
                Capture(Path.Combine(dir, $"f{shots++:0000}.jpg"));
            }
            if (t >= duration) Finish("ok");
        }

        static void Capture(string path)
        {
            var cam = Camera.main;
            if (!cam) return;
            const int W = 1280, H = 720;
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var prev = RenderTexture.active;
            capturing = true;
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                RenderPipeline.SubmitRenderRequest(cam, req);
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToJPG(92));
                Object.DestroyImmediate(tex);
            }
            finally { capturing = false; RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
        }

        static void Finish(string why)
        {
            var sb = new StringBuilder();
            var csv = new StringBuilder("name,t,growth,lod,h,rebuilds,cur,T,a0,sy,age,vis\n");
            var inv = CultureInfo.InvariantCulture;
            sb.Append($"GROW TEST {why}: {tracks.Count} plants, {frameMs.Count} frames, frame ms avg {Avg(frameMs):F1} p95 {Pct(frameMs, 0.95):F1} max {(frameMs.Count > 0 ? frameMs.Max() : 0):F1}, shots {shots}, morph {GrowingPlant.MorphStats}\n");
            foreach (var tr in tracks)
            {
                int n = tr.h.Count;
                for (int i = 0; i < n; i++)
                    csv.Append(tr.name).Append(',').Append(tr.t[i].ToString("F3", inv)).Append(',').Append(tr.g[i].ToString("F4", inv)).Append(',')
                       .Append(tr.lod[i]).Append(',').Append(tr.h[i].ToString("F4", inv)).Append(',').Append(tr.reb[i]).Append(',')
                       .Append(tr.cur[i]).Append(',').Append(tr.T[i].ToString("F4", inv)).Append(',').Append(tr.a0[i].ToString("F4", inv)).Append(',')
                       .Append(tr.sy[i].ToString("F4", inv)).Append(',').Append(tr.age[i].ToString("F4", inv)).Append(',').Append(tr.vis[i] ? 1 : 0).Append('\n');
                if (n < 20) { sb.Append($"  {tr.name}: too few samples\n"); continue; }
                // гладкость: насколько высота в кадре отходит от прямой по соседним ±6 кадрам (без смены уровня в окне)
                const int W = 6;
                var res = new List<double>();
                for (int i = W; i < n - W; i++)
                {
                    if (tr.g[i] < 0.05f || tr.g[i] > 0.985f || tr.h[i] < 0.05f) continue;
                    bool same = true;
                    for (int j = i - W; j <= i + W && same; j++) same = tr.lod[j] == tr.lod[i] && tr.vis[j];
                    if (!same) continue;
                    double st = 0, sh = 0, stt = 0, sth = 0; int m = 0;
                    for (int j = i - W; j <= i + W; j++) { if (j == i) continue; double x = tr.t[j] - tr.t[i]; st += x; sh += tr.h[j]; stt += x * x; sth += x * tr.h[j]; m++; }
                    double den = m * stt - st * st;
                    double b = den > 1e-12 ? (m * sth - st * sh) / den : 0, a = (sh - b * st) / m;
                    res.Add(Math.Abs(tr.h[i] - a) / tr.h[i]);
                }
                res.Sort();
                double Q(double q) => res.Count == 0 ? 0 : res[Math.Min(res.Count - 1, (int)(q * res.Count))] * 100;
                int steps = res.Count(r => r > 0.002);
                float secs = tr.t[n - 1] - tr.t[0];
                sb.Append($"  {tr.name}: growth {tr.g[0]:F2}→{tr.g[n - 1]:F2}, h→{tr.h[n - 1]:F2} м, lod≈{tr.lod.Average():F1}, rebuilds {(tr.reb[n - 1] - tr.reb[0]) / Math.Max(0.01, secs):F1}/с; отход от плавной кривой: медиана {Q(0.5):F3}%, 99% {Q(0.99):F2}%, max {Q(1):F2}%, кадров >0.2%: {steps} из {res.Count}\n");
            }
            File.WriteAllText(Path.Combine(Harness.Root, "shots", "grow.csv"), csv.ToString());
            if (pausedController) { pausedController.enabled = true; pausedController = null; }
            Stop();
            Harness.Append("result.log", sb.ToString());
        }

        static double Avg(List<float> v) => v.Count == 0 ? 0 : v.Average();
        static double Pct(List<float> v, double q)
        {
            if (v.Count == 0) return 0;
            var s = v.OrderBy(x => x).ToList();
            return s[Math.Min(s.Count - 1, (int)(q * s.Count))];
        }
    }
}
