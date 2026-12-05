// Студийные снимки для художественной проверки видов: серый стенд, одинаковые свет, камера и масштаб «до» и «после».
// Камеры и расстановка запоминаются при первом снимке вида (PFDev/shots/studio/frames.json) и потом не меняются —
// новая версия снимается ровно с тех же точек. Снимки — PFDev/shots/studio/<вид>-<метка>-<что>.png.
//   invoke PFDev.Studio Setup                       — сцена-стенд (копия сада без растений и декора)
//   invoke PFDev.Studio All <метка>                 — все материалы для ромашки, томата и эхеверии
//   invoke PFDev.Studio Set <вид> <метка>           — то же для одного вида
//   invoke PFDev.Studio Audit <метка>               — все 8 видов: рост, зёрна, уровни (для аудита)
//   invoke PFDev.Studio Film <вид> <метка> <кадров> — рост в Play Mode покадрово (JPG), настоящий плавный рост
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlantForge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PFDev
{
    public static class Studio
    {
        public const string ScenePath = "Assets/PFDev/Studio.unity";
        static string Dir => Path.Combine(Harness.Root, "shots", "studio");
        static string FramesPath => Path.Combine(Dir, "frames.json");
        static readonly List<GameObject> temp = new List<GameObject>();
        public static readonly double[] Stages = { 0, 0.1, 0.25, 0.5, 0.75, 1 };
        public static readonly int[] Seeds = { 1, 7, 12, 23, 42, 77 };
        public const int HeroSeed = 7;

        [Serializable] class Frame { public string key; public Vector3 pos; public Vector3 euler; public float fov; public float spacing; }
        [Serializable] class Frames { public List<Frame> list = new List<Frame>(); }
        static Frames frames;

        // ---------- сцена ----------
        public static string Setup()
        {
            if (EditorApplication.isPlaying) return "stop play mode first";
            var active = EditorSceneManager.GetActiveScene();
            if (active.isDirty && active.path != ScenePath) return $"not opened: '{active.path}' has unsaved changes";
            if (!File.Exists(ScenePath)) AssetDatabase.CopyAsset(GardenScene.ScenePath, ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            int removed = 0;
            foreach (var gp in Object.FindObjectsByType<GrowingPlant>(FindObjectsInactive.Include)) { if (gp) { Object.DestroyImmediate(gp.gameObject); removed++; } }
            var world = GameObject.Find("Сад");
            if (world)
                foreach (var t in world.transform.Cast<Transform>().ToList())
                    if (t.name != "Пол") { Object.DestroyImmediate(t.gameObject); removed++; }
            foreach (var w in Object.FindObjectsByType<PlantForgeWind>(FindObjectsInactive.Include)) w.strength = 0;
            var cam = Camera.main;
            if (cam && cam.transform.parent)
            {
                var player = cam.transform.parent.gameObject;
                cam.transform.SetParent(null, true);
                Object.DestroyImmediate(player);
            }
            EditorSceneManager.SaveScene(scene);
            return $"studio ready: removed {removed}, camera {(cam ? cam.name : "none")}";
        }

        static void Ensure()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                // не закрывать чужую работу: сцену с несохранёнными изменениями стенд не подменяет
                for (int i = 0; i < EditorSceneManager.sceneCount; i++)
                {
                    var sc = EditorSceneManager.GetSceneAt(i);
                    if (sc.isDirty) throw new InvalidOperationException($"в сцене «{(sc.path == "" ? sc.name : sc.path)}» несохранённые изменения — сохраните её, потом снимайте");
                }
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            if (frames == null)
                frames = File.Exists(FramesPath) ? JsonUtility.FromJson<Frames>(File.ReadAllText(FramesPath)) : new Frames();
        }

        static void SaveFrames()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FramesPath, JsonUtility.ToJson(frames, true));
        }

        static Frame Get(string key) => frames.list.FirstOrDefault(f => f.key == key);
        static Frame Put(Frame f) { frames.list.RemoveAll(x => x.key == f.key); frames.list.Add(f); SaveFrames(); return f; }

        /// <summary>Забыть камеры вида (следующий снимок кадрирует заново).</summary>
        public static string Forget(string id)
        {
            Ensure();
            int n = frames.list.RemoveAll(f => f.key.StartsWith(id + "/"));
            SaveFrames();
            return $"forgot {n} frames of {id}";
        }

        // ---------- растения ----------
        static GrowingPlant Spawn(PlantSpecies sp, Vector3 pos, double growth, int seed, float yaw = 0)
        {
            var go = new GameObject("PF " + sp.name) { hideFlags = HideFlags.DontSave };
            temp.Add(go);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var gp = go.AddComponent<GrowingPlant>();
            gp.findWall = false;
            gp.species = sp;
            gp.seed = seed;
            gp.growth = (float)growth;
            gp.support = GrowingPlant.SupportMode.None;
            gp.Refresh(true);
            return gp;
        }

        static void Cleanup()
        {
            foreach (var g in temp) if (g) Object.DestroyImmediate(g);
            temp.Clear();
        }

        /// <summary>Границы по самой геометрии уровня 0 (у рендереров границы с запасом на рост и ветер).</summary>
        static Bounds BoundsOf(IEnumerable<GrowingPlant> ps)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var p in ps)
            {
                var m = p.GetMesh(0);
                if (!m || m.vertexCount == 0) continue;
                var tr = p.transform;
                foreach (var v in m.vertices)
                {
                    var w = tr.TransformPoint(v);
                    if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
                }
            }
            if (!any) b = new Bounds(Vector3.up * 0.05f, Vector3.one * 0.1f);
            b.Encapsulate(b.center + Vector3.one * 0.01f); b.Encapsulate(b.center - Vector3.one * 0.01f);
            return b;
        }

        /// <summary>Наклон камеры по виду: плоские розетки снимаем выше.</summary>
        static float Pitch(string id, string view) => id == "succulent"
            ? (view == "rows" ? 30 : view == "top" ? 78 : 24)
            : (view == "rows" ? 7 : view == "top" ? 62 : 8);

        static Frame Fit(string key, Bounds b, float yaw, float pitch, float aspect, float fov, float margin = 1.08f)
        {
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 f = rot * Vector3.forward, r = rot * Vector3.right, u = rot * Vector3.up;
            float tv = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), th = tv * aspect, dist = 0.1f;
            var c = b.center;
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z) - c;
                float x = Vector3.Dot(p, r), y = Vector3.Dot(p, u), z = Vector3.Dot(p, f);
                dist = Mathf.Max(dist, Mathf.Abs(x) / th - z, Mathf.Abs(y) / tv - z);
            }
            dist *= margin;
            return new Frame { key = key, pos = c - f * dist, euler = new Vector3(pitch, yaw, 0), fov = fov };
        }

        static Texture2D Render(Frame fr, int w, int h, int lod = -1, IEnumerable<GrowingPlant> ps = null)
        {
            var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
            cam.fieldOfView = fr.fov;
            cam.transform.SetPositionAndRotation(fr.pos, Quaternion.Euler(fr.euler));
            float d = fr.pos.magnitude;
            cam.nearClipPlane = 0.01f; cam.farClipPlane = 600;
            if (ps != null) foreach (var p in ps) p.LodGroup.ForceLOD(lod);
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var prev = RenderTexture.active;
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = prev;
                ShaderUtil.allowAsyncCompilation = async;
                RenderTexture.ReleaseTemporary(rt);
                if (ps != null) foreach (var p in ps) if (p) p.LodGroup.ForceLOD(-1);
            }
        }

        static string Save(Texture2D tex, string file, bool jpg = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Dir, file)));
            var path = Path.Combine(Dir, file + (jpg ? ".jpg" : ".png"));
            File.WriteAllBytes(path, jpg ? tex.EncodeToJPG(88) : tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return Path.GetFileName(path);
        }

        static string Tris(GrowingPlant p) => $"{p.Triangles(0)}/{p.Triangles(1)}/{p.Triangles(2)}/{p.Triangles(3)}";

        // ---------- наборы ----------
        /// <summary>Ряд растений: стадии роста или зёрна. Расстановка и камера — из frames.json, если вид уже снимали.</summary>
        static string Row(string id, string tag, string what, IList<(double g, int seed)> items, float yaw, float pitch)
        {
            var sp = Shots.Find(id);
            if (!sp) return "no species " + id;
            string key = id + "/" + what;
            var fr = Get(key);
            float spacing;
            if (fr == null)
            {
                var probe = items.Select(it => Spawn(sp, Vector3.zero, 1, it.seed)).ToList();
                var wb = probe.Select(p => BoundsOf(new[] { p })).ToList();
                spacing = wb.Max(b => Mathf.Max(b.size.x, b.size.z)) * 1.05f;
                spacing = Mathf.Max(spacing, wb.Max(b => b.size.y) * 0.35f);
                Cleanup();
            }
            else spacing = fr.spacing;
            var ps = new List<GrowingPlant>();
            // первый — слева (камера смотрит на −z, бо́льший x — левее)
            float X(int i) => ((items.Count - 1) * 0.5f - i) * spacing;
            for (int i = 0; i < items.Count; i++)
                ps.Add(Spawn(sp, new Vector3(X(i), 0, 0), items[i].g, items[i].seed));
            if (fr == null)
            {
                var adult = items.Select((it, i) => Spawn(sp, new Vector3(X(i), 0, 0), 1, it.seed)).ToList();
                var b = BoundsOf(adult);
                b.Encapsulate(BoundsOf(ps));
                foreach (var a in adult) { temp.Remove(a.gameObject); Object.DestroyImmediate(a.gameObject); }
                fr = Fit(key, b, yaw, Pitch(id, "rows"), 2400f / 900f, 24, 1.1f);
                fr.spacing = spacing;
                Put(fr);
            }
            string file = Save(Render(fr, 2400, 900), $"{id}-{tag}-{what}");
            string stats = string.Join(" | ", ps.Select(p => $"{p.growth:0.##}#{p.seed}: {Tris(p)}"));
            Cleanup();
            return $"{file}: {stats}";
        }

        static string Angles(string id, string tag, int seed)
        {
            var sp = Shots.Find(id);
            var gp = Spawn(sp, Vector3.zero, 1, seed);
            var b = BoundsOf(new[] { gp });
            var res = new List<string>();
            float pv = Pitch(id, "side"), pt = Pitch(id, "top");
            var views = new (string n, float yaw, float pitch)[] { ("a0", 180, pv), ("a90", 270, pv), ("a180", 0, pv), ("a270", 90, pv), ("top", 180, pt) };
            foreach (var v in views)
            {
                string key = id + "/" + v.n;
                var fr = Get(key) ?? Put(Fit(key, b, v.yaw, v.pitch, 1f, 26, 1.12f));
                res.Add(Save(Render(fr, 1200, 1200), $"{id}-{tag}-{v.n}"));
            }
            string stats = $"tris {Tris(gp)}, organs {gp.Organs}, size {gp.Size:F3}, h {b.size.y:F3} w {b.size.x:F3}x{b.size.z:F3}";
            Cleanup();
            return string.Join(", ", res) + ": " + stats;
        }

        /// <summary>Крупный план: часть вида (по имени части, номер — из partIndex), точка — верхняя / ближайшая к камере вершина этой части.</summary>
        static string Close(string id, string tag, int seed, double growth, string partName, string pick, float radius, float yaw, float pitch, string what = "close")
        {
            var sp = Shots.Find(id);
            var gp = Spawn(sp, Vector3.zero, growth, seed);
            // крупный план кадрируется заново по одному правилу (часть, выбор точки, радиус, ракурс): форма меняется,
            // и неподвижная камера «до» смотрела бы мимо органа
            string key = id + "/" + what;
            Frame fr = null;
            {
                int pi = -1;
                Schema.Walk(sp.Species.root, (p, _, __) => { if (pi < 0 && p.name == partName) pi = gp.Instance.partIndex[p.id]; });
                var mesh = gp.GetMesh(0);
                var uv1 = new List<Vector3>();
                mesh.GetUVs(1, uv1);
                var vs = mesh.vertices;
                var pts = new List<Vector3>();
                for (int i = 0; i < vs.Length; i++) if (Mathf.RoundToInt(uv1[i].z) == pi) pts.Add(gp.transform.TransformPoint(vs[i]));
                if (pts.Count == 0) { Cleanup(); return $"{what}: part '{partName}' not found"; }
                var rot = Quaternion.Euler(pitch, yaw, 0);
                Vector3 fwd = rot * Vector3.forward;
                Vector3 c = pick == "top" ? pts.OrderByDescending(p => p.y).First()
                          : pick == "front" ? pts.OrderBy(p => Vector3.Dot(p, fwd)).First()
                          : pts.OrderBy(p => p.y).ElementAt(pts.Count / 2);
                var b = new Bounds(c, Vector3.one * radius * 2);
                fr = Fit(key, b, yaw, pitch, 1f, 22, 1.0f);
            }
            string file = Save(Render(fr, 1400, 1400), $"{id}-{tag}-{what}");
            Cleanup();
            return file;
        }

        /// <summary>Уровни детализации с одной точки (крупно, чтобы было видно разницу) и треугольники.</summary>
        static string Lods(string id, string tag, int seed)
        {
            var sp = Shots.Find(id);
            var gp = Spawn(sp, Vector3.zero, 1, seed);
            string key = id + "/lods";
            var fr = Get(key) ?? Put(Fit(key, BoundsOf(new[] { gp }), 180 - 12, Pitch(id, "side"), 1f, 26, 1.1f));
            var res = new List<string>();
            for (int l = 0; l < 4; l++) res.Add(Save(Render(fr, 900, 900, l, new[] { gp }), $"{id}-{tag}-lod{l}"));
            string stats = "tris " + Tris(gp);
            Cleanup();
            return string.Join(", ", res) + ": " + stats;
        }

        static readonly Dictionary<string, (string part, string pick, float radius, float yaw, float pitch, string part2, string pick2, float radius2, float yaw2, float pitch2)> CloseUps =
            new Dictionary<string, (string, string, float, float, float, string, string, float, float, float)>
            {
                ["daisy"] = ("Корзинка", "top", 0.04f, 180, 35, "Розетка", "front", 0.07f, 180, 30),
                ["tomato"] = ("Томат", "front", 0.1f, 180, 8, "Листочки", "front", 0.14f, 200, 25),
                ["succulent"] = ("Листья розетки", "top", 0.07f, 180, 50, "Листья розетки", "front", 0.045f, 180, 10),
            };

        public static string Set(string id, string tag)
        {
            Ensure();
            var log = new List<string>();
            try
            {
                log.Add(Row(id, tag, "stages", Stages.Select(g => (g, HeroSeed)).ToList(), 180 - 10, 7));
                log.Add(Row(id, tag, "seeds", Seeds.Select(s => (1.0, s)).ToList(), 180 - 10, 9));
                log.Add(Angles(id, tag, HeroSeed));
                if (CloseUps.TryGetValue(id, out var c))
                {
                    log.Add(Close(id, tag, HeroSeed, 1, c.part, c.pick, c.radius, c.yaw, c.pitch, "close"));
                    log.Add(Close(id, tag, HeroSeed, 1, c.part2, c.pick2, c.radius2, c.yaw2, c.pitch2, "close2"));
                }
                log.Add(Lods(id, tag, HeroSeed));
            }
            catch (Exception e) { log.Add("ERROR " + e); }
            finally { Cleanup(); }
            return id + " [" + tag + "]\n  " + string.Join("\n  ", log);
        }

        /// <summary>Много зёрен: rows рядов по 8 взрослых растений (зёрна 101, 102, …) — узнаётся ли вид у любого зерна.
        /// invoke PFDev.Studio Many succulent after 3</summary>
        public static string Many(string id, string tag, int rows)
        {
            Ensure();
            var log = new List<string>();
            try
            {
                for (int r = 0; r < rows; r++)
                    log.Add(Row(id, tag, "many" + r, Enumerable.Range(101 + r * 8, 8).Select(s => (1.0, s)).ToList(), 180 - 10, 9));
            }
            catch (Exception e) { log.Add("ERROR " + e); }
            finally { Cleanup(); }
            return id + " [" + tag + "] many\n  " + string.Join("\n  ", log);
        }

        public static string All(string tag) => string.Join("\n", new[] { "succulent", "daisy", "tomato" }.Select(id => Set(id, tag)));

        /// <summary>Забыть все камеры (снимать «до» заново).</summary>
        public static string ForgetAll() { Ensure(); int n = frames.list.Count; frames.list.Clear(); SaveFrames(); return $"forgot {n}"; }

        /// <summary>Аудит: все 8 видов — рост, зёрна, уровни.</summary>
        public static string Audit(string tag)
        {
            Ensure();
            var log = new List<string>();
            foreach (var id in Shots.All)
            {
                try
                {
                    log.Add(Row(id, tag, "stages", Stages.Select(g => (g, HeroSeed)).ToList(), 180 - 10, 7));
                    log.Add(Row(id, tag, "seeds", Seeds.Select(s => (1.0, s)).ToList(), 180 - 10, 9));
                    log.Add(Lods(id, tag, HeroSeed));
                }
                catch (Exception e) { log.Add(id + " ERROR " + e.Message); }
                finally { Cleanup(); }
            }
            return string.Join("\n", log);
        }

        // ---------- фильм роста (Play Mode, настоящий плавный рост) ----------
        /// <summary>Рост в Play Mode через публичный API (режим Auto, плавный рост с парами форм), кадры — шагами
        /// EditorApplication.Step, камера «спереди» как у снимков. Пишет MP4 (UnityEditor.Media.MediaEncoder, H.264).</summary>
        public static string Film(string id, string tag, int shots)
        {
            if (!EditorApplication.isPlaying) return "start play mode in the studio scene first";
            var sp = Shots.Find(id);
            if (!sp) return "no species " + id;
            Ensure();
            var fr = Get(id + "/a0");
            if (fr == null) return "shoot the stills first (camera a0)";
            EditorApplication.isPaused = true;
            var p = GrowingPlant.Create(sp, HeroSeed, 0, GrowthMode.Auto, Vector3.zero, Quaternion.identity);
            const int stepsPer = 2;                                          // Step = 0.02 с игры → кадр фильма = 0.04 с
            p.daysPerSecond = (float)(p.GrowthDuration / (shots * stepsPer * 0.02));
            Directory.CreateDirectory(Path.Combine(Dir, "film"));
            string path = Path.Combine(Dir, "film", $"{id}-{tag}.mp4");
            if (File.Exists(path)) File.Delete(path);
            const int W = 960, H = 960;
            var vattr = new UnityEditor.Media.VideoTrackAttributes
            {
                frameRate = new UnityEditor.Media.MediaRational(30), width = W, height = H, includeAlpha = false,
                bitRateMode = UnityEditor.VideoBitrateMode.High,
            };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int frames = 0;
            using (var enc = new UnityEditor.Media.MediaEncoder(path, vattr))
            {
                for (int i = 0; i < shots + 24; i++)
                {
                    for (int k = 0; k < stepsPer; k++) EditorApplication.Step();
                    var tex = Render(fr, W, H);
                    var rgba = new Texture2D(W, H, TextureFormat.RGBA32, false);
                    rgba.SetPixels32(tex.GetPixels32());
                    rgba.Apply();
                    enc.AddFrame(rgba);
                    Object.DestroyImmediate(rgba);
                    Object.DestroyImmediate(tex);
                    frames++;
                }
            }
            float g = p.Growth;
            Object.Destroy(p.gameObject);
            EditorApplication.Step();
            return $"film {Path.GetFileName(path)}: {frames} frames @30 fps, growth {g:0.###}, {sw.Elapsed.TotalSeconds:F0} s";
        }
    }
}
