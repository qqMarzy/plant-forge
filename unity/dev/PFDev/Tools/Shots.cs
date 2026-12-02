// Снимки растений для проверки на глаз: ряд видов, рост, лоза на стене, уровни детализации.
// Пишет PNG в PFDev/shots. Сцена-лаборатория — копия SampleScene с полом и стеной.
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
    public static class Shots
    {
        const string ScenePath = "Assets/PFDev/Lab.unity";
        public static readonly string[] All = { "wildflower", "daisy", "wheat", "succulent", "cactus", "tomato", "tree", "vine" };
        static string Dir => Path.Combine(Harness.Root, "shots");
        static readonly List<GameObject> temp = new List<GameObject>();

        public static PlantSpecies Find(string id)
        {
            foreach (var g in AssetDatabase.FindAssets("t:PlantSpecies", new[] { "Assets", "Packages/com.qqmarzy.plantforge" }))
            {
                var s = AssetDatabase.LoadAssetAtPath<PlantSpecies>(AssetDatabase.GUIDToAssetPath(g));
                if (s && (s.Species.id == id || s.name == id)) return s;
            }
            return null;
        }

        static Material Mat(string name, Color c)
        {
            string p = "Assets/PFDev/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        public static void EnsureScene()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                if (!File.Exists(ScenePath)) AssetDatabase.CopyAsset("Assets/Scenes/SampleScene.unity", ScenePath);
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            if (!GameObject.Find("PF Ground"))
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
                g.name = "PF Ground";
                g.transform.localScale = new Vector3(6, 1, 6);
                g.GetComponent<Renderer>().sharedMaterial = Mat("Ground", new Color(0.46f, 0.41f, 0.35f));
                Object.DestroyImmediate(g.GetComponent<Collider>());
            }
            var sun = Object.FindAnyObjectByType<Light>();
            if (sun && sun.type == LightType.Directional && !GameObject.Find("Свет и цвет (Plant Forge)")) sun.transform.rotation = Quaternion.Euler(42, 155, 0);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }

        static GrowingPlant Spawn(PlantSpecies sp, Vector3 pos, double frac, int seed, bool wall)
        {
            var go = new GameObject("PF " + sp.name) { hideFlags = HideFlags.DontSave };
            temp.Add(go);
            go.transform.position = pos;
            var gp = go.AddComponent<GrowingPlant>();
            gp.findWall = false;
            gp.species = sp;
            gp.seed = seed;
            gp.growth = (float)frac;
            gp.support = wall ? GrowingPlant.SupportMode.Wall : GrowingPlant.SupportMode.None;
            gp.wallDistance = 0.18f;
            gp.Refresh(true);
            return gp;
        }

        static void Wall(float x0, float x1, float h)
        {
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            w.name = "PF Wall";
            w.hideFlags = HideFlags.DontSave;
            temp.Add(w);
            Object.DestroyImmediate(w.GetComponent<Collider>());
            w.transform.position = new Vector3((x0 + x1) / 2, h / 2, -0.18f - 0.05f);
            w.transform.localScale = new Vector3(x1 - x0, h, 0.1f);
            w.GetComponent<Renderer>().sharedMaterial = Mat("Wall", new Color(0.74f, 0.71f, 0.66f));
        }

        static Bounds BoundsOf(IEnumerable<GrowingPlant> ps)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var p in ps)
                foreach (var r in p.GetComponentsInChildren<Renderer>())
                {
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
            return b;
        }

        static void Cleanup()
        {
            foreach (var g in temp) if (g) Object.DestroyImmediate(g);
            temp.Clear();
        }

        // ряд растений слева направо с промежутком gap (доля ширины)
        static List<GrowingPlant> Row(IList<(PlantSpecies sp, double frac, int seed)> items, bool wall, float gap = 0.12f)
        {
            var ps = new List<GrowingPlant>();
            float x = 0;
            foreach (var it in items)
            {
                var gp = Spawn(it.sp, Vector3.zero, it.frac, it.seed, wall);
                var b = BoundsOf(new[] { gp });
                float half = Mathf.Max(0.05f, b.extents.x);
                x += half;
                gp.transform.position = new Vector3(-x - b.center.x, 0, 0);
                x += half + Mathf.Max(0.08f, gap * b.size.y);
                ps.Add(gp);
            }
            return ps;
        }

        static void Frame(Camera cam, Bounds b, float yaw, float pitch, float aspect, float fov = 26)
        {
            cam.fieldOfView = fov;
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
            dist *= 1.06f;
            cam.transform.SetPositionAndRotation(c - f * dist, rot);
            cam.nearClipPlane = Mathf.Max(0.01f, dist * 0.01f);
            cam.farClipPlane = dist * 20 + 60;
        }

        static Texture2D Render(Camera cam, int w, int h)
        {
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
            }
        }

        static string Save(Texture2D tex, string file)
        {
            Directory.CreateDirectory(Dir);
            var path = Path.Combine(Dir, file + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return path;
        }

        static Camera Cam()
        {
            var cam = Camera.main;
            if (!cam) cam = Object.FindAnyObjectByType<Camera>();
            return cam;
        }

        static string Shoot(List<GrowingPlant> ps, float yaw, float pitch, int w, int h, string file, int lod = 0, Bounds? extra = null)
        {
            foreach (var p in ps) p.LodGroup.ForceLOD(lod);
            var cam = Cam();
            var b = BoundsOf(ps);
            if (extra.HasValue) b.Encapsulate(extra.Value);
            Frame(cam, b, yaw, pitch, (float)w / h);
            return Save(Render(cam, w, h), file);
        }

        static string Stats(List<GrowingPlant> ps) =>
            string.Join("; ", ps.Select(p => $"{p.species.Species.id}@{p.growth:F2}: organs {p.Organs}, tris {p.Triangles(0)}/{p.Triangles(1)}/{p.Triangles(2)}/{p.Triangles(3)}, size {p.Size:F2}"));

        /// <summary>Все виды взрослыми в одном масштабе рядом с человеком ростом 1.8 м (плющ — на стене).</summary>
        public static string ScaleLineup(int seed, string file)
        {
            EnsureScene();
            try
            {
                var ps = new List<GrowingPlant>();
                float x = 0;
                void Place(GrowingPlant gp, float extraGap = 0)
                {
                    var b = BoundsOf(new[] { gp });
                    float half = Mathf.Max(0.05f, b.extents.x);
                    x += half;
                    gp.transform.position = new Vector3(-x - (b.center.x - gp.transform.position.x), 0, 0);
                    x += half + 0.25f + extraGap;
                }
                // человек
                var man = new GameObject("PF Man") { hideFlags = HideFlags.DontSave };
                temp.Add(man);
                var mat = Mat("Man", new Color(0.42f, 0.5f, 0.62f));
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.transform.SetParent(man.transform, false);
                body.transform.localPosition = new Vector3(0, 0.78f, 0);
                body.transform.localScale = new Vector3(0.4f, 0.78f, 0.28f);
                var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                head.transform.SetParent(man.transform, false);
                head.transform.localPosition = new Vector3(0, 1.68f, 0);
                head.transform.localScale = Vector3.one * 0.24f;
                foreach (var r in man.GetComponentsInChildren<Renderer>()) { r.sharedMaterial = mat; Object.DestroyImmediate(r.GetComponent<Collider>()); }
                x += 0.25f;
                man.transform.position = new Vector3(-x, 0, 0);
                x += 0.5f;
                foreach (var id in All)
                {
                    var sp = Find(id);
                    if (!sp) continue;
                    bool wall = id == "vine";
                    var gp = Spawn(sp, Vector3.zero, 1, seed, wall);
                    float x0 = x;
                    Place(gp, wall ? 0.2f : 0);
                    if (wall) Wall(-(x - 0.1f), -(x0 - 0.3f), 2.6f);
                    ps.Add(gp);
                }
                var bm = new Bounds(man.transform.position + Vector3.up * 0.9f, new Vector3(0.4f, 1.8f, 0.3f));
                return Shoot(ps, 180 - 10, 6, 2800, 900, file, 0, bm) + "\n" + string.Join("; ", ps.Select(p => { var b = BoundsOf(new[] { p }); return $"{p.species.Species.id}: h {b.max.y:F2} w {b.size.x:F2}"; }));
            }
            finally { Cleanup(); }
        }

        /// <summary>Пересохранить .meta у файлов видов пакета (старый формат без serializedVersion даёт предупреждение).</summary>
        public static string ReserializePresets()
        {
            var paths = AssetDatabase.FindAssets("t:PlantSpecies", new[] { "Packages/com.qqmarzy.plantforge" }).Select(AssetDatabase.GUIDToAssetPath).ToList();
            AssetDatabase.ForceReserializeAssets(paths, ForceReserializeAssetsOptions.ReserializeMetadata);
            return "reserialized " + string.Join(", ", paths.Select(Path.GetFileName));
        }

        /// <summary>Все виды в ряд.</summary>
        public static string Lineup(int lod, double frac, int seed, string file)
        {
            EnsureScene();
            try
            {
                var items = All.Select(Find).Where(s => s).Select(s => (s, frac, seed)).ToList();
                var ps = Row(items, false, 0.1f);
                return Shoot(ps, 180 - 14, 9, 2400, 900, file, lod) + "\n" + Stats(ps);
            }
            finally { Cleanup(); }
        }

        /// <summary>Рост одного вида: несколько растений разного возраста.</summary>
        public static string Grow(string id, int seed, string file)
        {
            EnsureScene();
            try
            {
                var sp = Find(id);
                bool wall = id == "vine";
                double[] fr = { 0.08, 0.2, 0.35, 0.55, 0.75, 1 };
                var ps = Row(fr.Select(f => (sp, f, seed)).ToList(), wall, 0.05f);
                if (wall) { var b = BoundsOf(ps); Wall(b.min.x - 0.5f, b.max.x + 0.5f, b.max.y + 0.4f); }
                return Shoot(ps, wall ? 180 : 180 - 12, wall ? 4 : 8, 2400, 900, file) + "\n" + Stats(ps);
            }
            finally { Cleanup(); }
        }

        /// <summary>Один вид крупно: yaw — откуда смотрим (180 — спереди), pitch — сверху.</summary>
        public static string One(string id, double frac, int seed, int lod, float yaw, float pitch, string file)
        {
            EnsureScene();
            try
            {
                var sp = Find(id);
                bool wall = id == "vine";
                var ps = new List<GrowingPlant> { Spawn(sp, Vector3.zero, frac, seed, wall) };
                if (wall) { var b = BoundsOf(ps); Wall(b.min.x - 1.5f, b.max.x + 1.5f, b.max.y + 1f); }
                return Shoot(ps, yaw, pitch, 1600, 1600, file, lod) + "\n" + Stats(ps);
            }
            finally { Cleanup(); }
        }

        /// <summary>Уровни детализации так, как их видит игрок: растение на своей доле высоты экрана, крупно (пиксели укрупнены).</summary>
        public static string Lods(string id, double frac, int seed, string file) => LodSheet(id, frac, seed, file, 540);

        /// <summary>Таблица уровней: по строке на вид (ids через запятую), по столбцу на уровень.</summary>
        public static string LodSheet(string ids, double frac, int seed, string file, int cell)
        {
            EnsureScene();
            var list = ids == "all" ? All : ids.Split(',');
            var sheet = new Texture2D(cell * 4, cell * list.Length, TextureFormat.RGB24, false, false);
            var stats = new List<string>();
            try
            {
                for (int row = 0; row < list.Length; row++)
                {
                    var sp = Find(list[row]);
                    if (!sp) continue;
                    bool wall = list[row] == "vine";
                    var gp = Spawn(sp, Vector3.zero, frac, seed, wall);
                    var ps = new List<GrowingPlant> { gp };
                    if (wall) { var b0 = BoundsOf(ps); Wall(b0.min.x - 6f, b0.max.x + 6f, b0.max.y + 4f); }
                    const int H = 1080, W = 1920;
                    float[] rel = { 0.9f, 0.45f, 0.14f, 0.045f };
                    var cam = Cam();
                    var b = BoundsOf(ps);
                    float size = gp.Size;
                    for (int lod = 0; lod < 4; lod++)
                    {
                        gp.LodGroup.ForceLOD(lod);
                        float fov = 40, tv = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                        float dist = size / (2 * rel[lod] * tv);
                        var rot = Quaternion.Euler(6, wall ? 180 : 168, 0);
                        cam.fieldOfView = fov;
                        cam.transform.SetPositionAndRotation(b.center - rot * Vector3.forward * dist, rot);
                        cam.nearClipPlane = 0.02f; cam.farClipPlane = dist * 4 + 50;
                        var img = Render(cam, W, H);
                        int side = Mathf.Clamp(Mathf.CeilToInt(rel[lod] * H * 1.15f), 8, H);
                        int cx = W / 2, cy = H / 2, y0 = (list.Length - 1 - row) * cell;
                        for (int y = 0; y < cell; y++)
                            for (int x = 0; x < cell; x++)
                            {
                                int sx = cx - side / 2 + x * side / cell, sy = cy - side / 2 + y * side / cell;
                                sheet.SetPixel(lod * cell + x, y0 + y, (sx >= 0 && sx < W && sy >= 0 && sy < H) ? img.GetPixel(sx, sy) : Color.black);
                            }
                        Object.DestroyImmediate(img);
                    }
                    stats.Add(Stats(ps));
                    Cleanup();
                }
                sheet.Apply();
                return Save(sheet, file) + "\n" + string.Join("\n", stats);
            }
            finally { Cleanup(); }
        }

        /// <summary>Проверка роста в игре: три растения с нуля, камера на них, вход в Play Mode.</summary>
        public static string PlayTest()
        {
            EnsureScene();
            PlayClean();
            var ids = new[] { "daisy", "tomato", "vine" };
            float x = -1.6f;
            foreach (var id in ids)
            {
                var sp = Find(id);
                var go = new GameObject("PF Play " + id);
                go.transform.position = new Vector3(x, 0, 0);
                var gp = go.AddComponent<GrowingPlant>();
                gp.species = sp;
                gp.seed = 7;
                gp.growth = 0;
                gp.growOnPlay = true;
                gp.daysPerSecond = 1.6f;
                gp.findWall = false;
                gp.support = id == "vine" ? GrowingPlant.SupportMode.Wall : GrowingPlant.SupportMode.None;
                x += 1.6f;
            }
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            w.name = "PF Play Wall";
            Object.DestroyImmediate(w.GetComponent<Collider>());
            w.transform.position = new Vector3(1.6f, 1.5f, -0.23f);
            w.transform.localScale = new Vector3(3.2f, 3f, 0.1f);
            w.GetComponent<Renderer>().sharedMaterial = Mat("Wall", new Color(0.74f, 0.71f, 0.66f));
            var cam = Cam();
            cam.fieldOfView = 34;
            cam.transform.SetPositionAndRotation(new Vector3(0, 1.3f, 6.2f), Quaternion.Euler(8, 180, 0));
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            EditorApplication.isPlaying = true;
            return "play";
        }

        /// <summary>Убрать объекты проверки роста.</summary>
        public static string PlayClean()
        {
            int n = 0;
            foreach (var g in Object.FindObjectsByType<GameObject>())
                if (g && g.name.StartsWith("PF Play")) { Object.DestroyImmediate(g); n++; }
            if (n > 0) EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            return "removed " + n;
        }

        /// <summary>Почему окно считает вид изменённым: первое расхождение рабочего JSON и сохранённого.</summary>
        public static string WindowDiff()
        {
            var ws = Resources.FindObjectsOfTypeAll<PlantForge.Editor.PlantForgeWindow>();
            if (ws.Length == 0) return "no window";
            var w = ws[0];
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            var t = w.GetType();
            string saved = t.GetField("savedJson", F)?.GetValue(w) as string ?? "";
            var st = t.GetField("state", F)?.GetValue(w) as PlantForge.Editor.PlantEditState;
            string cur = st ? st.json : "";
            int i = 0;
            while (i < saved.Length && i < cur.Length && saved[i] == cur[i]) i++;
            string ctx(string x) => x.Substring(Math.Max(0, i - 120), Math.Min(260, x.Length - Math.Max(0, i - 120)));
            string renorm = "";
            try { renorm = Species.FromJson(saved).ToJsonText() == saved ? "idempotent" : "NOT idempotent"; } catch (Exception e) { renorm = e.Message; }
            return $"saved {saved.Length} cur {cur.Length} equal {saved == cur} firstDiff {i} {renorm}\n--- saved:\n{ctx(saved)}\n--- cur:\n{ctx(cur)}";
        }

        /// <summary>Открыть вид так же, как двойным щелчком в окне Project (через OnOpenAsset).</summary>
        public static string OpenAsset(string id)
        {
            var s = Find(id);
            if (!s) return "not found " + id;
            Selection.activeObject = s;
            return "OpenAsset=" + AssetDatabase.OpenAsset(s);
        }

        /// <summary>Уютный уголок сада: все виды вместе, плющ на стене, камера на высоте взгляда.</summary>
        public static string Garden(string file)
        {
            EnsureScene();
            try
            {
                var spots = new (string id, float x, float z, float yaw, int seed)[]
                {
                    ("vine", -0.4f, -1.3f, 0, 7), ("tomato", 1.3f, 0.1f, 40, 7), ("daisy", -1.5f, 0.5f, 10, 3),
                    ("wildflower", 2.5f, -0.9f, 70, 5), ("wheat", -2.7f, -0.5f, 0, 11), ("cactus", 0.35f, 1.25f, 30, 4),
                    ("succulent", -0.7f, 1.6f, 0, 9), ("tree", 4.3f, -2.6f, 20, 7), ("daisy", -3.4f, 1.0f, 80, 8),
                };
                var ps = new List<GrowingPlant>();
                foreach (var sp in spots)
                {
                    var asset = Find(sp.id);
                    if (!asset) continue;
                    var gp = Spawn(asset, new Vector3(sp.x, 0, sp.z), 1, sp.seed, sp.id == "vine");
                    gp.transform.rotation = Quaternion.Euler(0, sp.yaw, 0);
                    gp.MarkDirty();
                    gp.Refresh(true);
                    gp.LodGroup.ForceLOD(-1);
                    ps.Add(gp);
                }
                var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
                w.name = "PF Wall";
                w.hideFlags = HideFlags.DontSave;
                temp.Add(w);
                Object.DestroyImmediate(w.GetComponent<Collider>());
                w.transform.position = new Vector3(-0.4f, 1.4f, -1.3f - 0.23f);
                w.transform.localScale = new Vector3(3.6f, 2.8f, 0.1f);
                w.GetComponent<Renderer>().sharedMaterial = Mat("Wall", new Color(0.74f, 0.71f, 0.66f));
                var cam = Cam();
                cam.fieldOfView = 40;
                cam.transform.SetPositionAndRotation(new Vector3(0.3f, 1.9f, 6.6f), Quaternion.Euler(10, 180, 0));
                cam.nearClipPlane = 0.05f; cam.farClipPlane = 600;
                return Save(Render(cam, 1920, 1080), file) + "\n" + Stats(ps);
            }
            finally { Cleanup(); }
        }

        /// <summary>Яркая уютная графика (команда пакета) + земля сада в лаборатории.</summary>
        public static string ApplyLook()
        {
            EnsureScene();
            var r = PlantForge.Editor.PlantForgeLook.Apply();
            var g = AssetDatabase.LoadAssetAtPath<Material>("Assets/PFDev/Ground.mat");
            if (g) { g.SetColor("_BaseColor", new Color(0.45f, 0.36f, 0.27f)); EditorUtility.SetDirty(g); }
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            return r;
        }

        /// <summary>Открыть вид в окне-конструкторе.</summary>
        public static string Open(string id)
        {
            var s = Find(id);
            if (!s) return "not found " + id;
            PlantForge.Editor.PlantForgeWindow.Open(s);
            return "opened " + AssetDatabase.GetAssetPath(s);
        }

        /// <summary>Набор снимков для проверки (всё сразу).</summary>
        public static string Suite()
        {
            var r = new List<string>
            {
                Lineup(0, 1, 7, "lineup"),
                One("vine", 1, 7, 0, 180, 4, "vine-front"),
                One("tomato", 1, 7, 0, 160, 10, "tomato"),
                Grow("tomato", 7, "grow-tomato"),
                LodSheet("all", 1, 7, "lods-all", 270),
            };
            return string.Join("\n", r);
        }
    }
}
