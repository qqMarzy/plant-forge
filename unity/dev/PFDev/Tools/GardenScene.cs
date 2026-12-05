// Сцена-сад для прогулки от первого лица в духе серого демо-стенда: тёмный пол с сеткой, светлые
// серые блоки (грядка, подиум, стена для плюща, скамьи, наклонённые столбы), далёкие стены в дымке.
// Цветные — только растения. Свет и постобработка — пресет «Серый демо-стенд» из пакета.
using System;
using System.Collections.Generic;
using System.IO;
using PlantForge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PFDev
{
    public static class GardenScene
    {
        public const string ScenePath = "Assets/Scenes/Сад.unity";
        const string MatDir = "Assets/Scenes/Сад";
        const string MeshDir = "Assets/Scenes/Сад/Блоки";

        // ---------- блоки со скошенными рёбрами: на фасках ловится свет, края читаются ----------
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

        static void PrepareFolders()
        {
            meshes.Clear();
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Scenes", "Сад");
            // старые цветные материалы сада больше не нужны
            foreach (var n in new[] { "Земля", "Газон", "Песок", "Грядка", "Дерево", "Стена" })
                AssetDatabase.DeleteAsset($"{MatDir}/{n}.mat");
            AssetDatabase.DeleteAsset(MeshDir);
            AssetDatabase.CreateFolder(MatDir, "Блоки");
        }

        public static Mesh BevelBox(Vector3 size, float bevel)
        {
            string key = $"{size.x:0.###}x{size.y:0.###}x{size.z:0.###} b{bevel:0.###}".Replace(',', '.');
            if (meshes.TryGetValue(key, out var cached)) return cached;
            var h = size * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.45f);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            void Tri(Vector3 a, Vector3 c, Vector3 d, Vector3 nn)
            {
                if (Vector3.Dot(Vector3.Cross(c - a, d - a), nn) < 0) { var x = c; c = d; d = x; }
                int i = v.Count; v.Add(a); v.Add(c); v.Add(d); n.Add(nn); n.Add(nn); n.Add(nn); t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }
            void Quad(Vector3 a, Vector3 c, Vector3 d, Vector3 e, Vector3 nn) { Tri(a, c, d, nn); Tri(a, d, e, nn); }
            // 6 граней
            for (int ax = 0; ax < 3; ax++)
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    int u = (ax + 1) % 3, w = (ax + 2) % 3;
                    Vector3 P(float pu, float pw) { var p = Vector3.zero; p[ax] = sgn * h[ax]; p[u] = pu; p[w] = pw; return p; }
                    var nn = Vector3.zero; nn[ax] = sgn;
                    float hu = h[u] - b, hw = h[w] - b;
                    Quad(P(-hu, -hw), P(hu, -hw), P(hu, hw), P(-hu, hw), nn);
                }
            // 12 фасок по рёбрам
            for (int ax = 0; ax < 3; ax++)                       // ребро идёт вдоль оси ax
            {
                int u = (ax + 1) % 3, w = (ax + 2) % 3;
                for (int su = -1; su <= 1; su += 2)
                    for (int sw = -1; sw <= 1; sw += 2)
                    {
                        Vector3 P(float along, float pu, float pw) { var p = Vector3.zero; p[ax] = along; p[u] = pu; p[w] = pw; return p; }
                        float l = h[ax] - b;
                        var a1 = P(-l, su * h[u], sw * (h[w] - b)); var a2 = P(l, su * h[u], sw * (h[w] - b));
                        var b1 = P(-l, su * (h[u] - b), sw * h[w]); var b2 = P(l, su * (h[u] - b), sw * h[w]);
                        var nn = Vector3.zero; nn[u] = su; nn[w] = sw;
                        Quad(a1, a2, b2, b1, nn.normalized);
                    }
            }
            // 8 треугольников в углах
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        var A = new Vector3(sx * h.x, sy * (h.y - b), sz * (h.z - b));
                        var B = new Vector3(sx * (h.x - b), sy * h.y, sz * (h.z - b));
                        var C = new Vector3(sx * (h.x - b), sy * (h.y - b), sz * h.z);
                        Tri(A, B, C, new Vector3(sx, sy, sz).normalized);
                    }
            var m = new Mesh { name = "Блок " + key };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0);
            var uv = new List<Vector2>(v.Count);
            for (int i = 0; i < v.Count; i++) uv.Add(new Vector2(v[i].x + v[i].z, v[i].y));
            m.SetUVs(0, uv);
            m.RecalculateBounds();
            m.RecalculateTangents();
            AssetDatabase.CreateAsset(m, $"{MeshDir}/{key}.asset");
            meshes[key] = m;
            return m;
        }

        static GameObject Block(string name, Vector3 center, Vector3 size, Material m, Transform parent, Quaternion? rot = null, bool collider = true, float bevel = 0.02f)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = center;
            g.transform.localRotation = rot ?? Quaternion.identity;
            g.AddComponent<MeshFilter>().sharedMesh = BevelBox(size, bevel);
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
            if (collider) g.AddComponent<BoxCollider>().size = size;
            return g;
        }

        // наклонённый столб с тёмным кронштейном, как в демо-сценах
        static void Pillar(Vector3 pos, float yaw, float lean, float height, Material m, Material dark, Transform parent)
        {
            var p = new GameObject("Столб").transform;
            p.SetParent(parent, false);
            p.localPosition = pos;
            p.localRotation = Quaternion.Euler(0, yaw, lean);
            Block("Ствол", new Vector3(0, height / 2 - 0.3f, 0), new Vector3(0.42f, height, 0.42f), m, p);
            Block("Кронштейн", new Vector3(0, height * 0.36f, 0.3f), new Vector3(0.1f, 0.09f, 0.6f), dark, p, null, false, 0.01f);
            Block("Кронштейн", new Vector3(0, height * 0.36f - 0.12f, 0.5f), new Vector3(0.08f, 0.32f, 0.08f), dark, p, null, false, 0.01f);
        }

        static int count;
        public static float GrowSpeed = 0.5f;   // дней роста за секунду игры: всё вырастает примерно за минуту
        static GrowingPlant Plant(string id, Vector3 pos, float yaw, int seed, Transform parent, float growth = 1, bool wall = false, float grow = 0)
        {
            var sp = Shots.Find(id);
            var go = new GameObject(sp ? sp.name : id);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var gp = go.AddComponent<GrowingPlant>();
            gp.species = sp;
            gp.seed = seed;
            gp.growth = growth;
            gp.findWall = false;
            gp.support = wall ? GrowingPlant.SupportMode.Wall : GrowingPlant.SupportMode.None;
            gp.wallDistance = 0.18f;
            gp.growOnPlay = true;
            gp.startGrowth = 0;
            gp.daysPerSecond = grow > 0 ? grow : GrowSpeed;
            gp.MarkDirty();
            gp.Refresh(true);
            count++;
            return gp;
        }

        static void Trunk(GrowingPlant p, float r, float h)
        {
            var c = p.gameObject.AddComponent<CapsuleCollider>();
            c.radius = r; c.height = h; c.center = new Vector3(0, h / 2, 0);
        }

        public static string Build()
        {
            count = 0;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            foreach (var r in scene.GetRootGameObjects())
                if (r.GetComponent<Camera>()) Object.DestroyImmediate(r);
            PrepareFolders();

            var floorM = PlantForge.Editor.PlantForgeLook.GridFloor();
            var blockM = PlantForge.Editor.PlantForgeLook.GridBlock(false);
            var tiltM = PlantForge.Editor.PlantForgeLook.GridBlock(true);
            var darkM = PlantForge.Editor.PlantForgeLook.GridDark();
            var farM = PlantForge.Editor.PlantForgeLook.GridFloor(true);   // далёкие стены — тёмные, как пол

            var world = new GameObject("Сад").transform;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Пол";
            floor.transform.SetParent(world, false);
            floor.transform.localScale = new Vector3(30, 1, 30);          // 300 × 300 м: края тонут в дымке
            floor.GetComponent<Renderer>().sharedMaterial = floorM;

            // стена с плющом
            var wallT = new GameObject("Стена с плющом").transform;
            wallT.SetParent(world, false);
            wallT.localPosition = new Vector3(0, 0, -6);
            Block("Стена", new Vector3(0, 1.3f, -0.18f - 0.125f), new Vector3(6.4f, 2.6f, 0.25f), blockM, wallT);
            Block("Карниз", new Vector3(0, 2.65f, -0.18f - 0.125f), new Vector3(6.6f, 0.1f, 0.4f), blockM, wallT, null, true, 0.012f);
            Plant("vine", new Vector3(-2.1f, 0, 0), 0, 7, wallT, 1, true);
            Plant("vine", new Vector3(0f, 0, 0), 0, 12, wallT, 1, true);
            Plant("vine", new Vector3(2.1f, 0, 0), 0, 21, wallT, 1, true);

            // грядка: серые борта, внутри — тёмный «пол» с сеткой
            var bed = new GameObject("Грядка с томатами").transform;
            bed.SetParent(world, false);
            bed.localPosition = new Vector3(-4.2f, 0, 0.8f);
            Block("Земля грядки", new Vector3(0, 0.12f, 0), new Vector3(1.2f, 0.24f, 4.2f), floorM, bed, null, true, 0.005f);
            Block("Борт", new Vector3(-0.64f, 0.15f, 0), new Vector3(0.08f, 0.3f, 4.36f), blockM, bed, null, true, 0.012f);
            Block("Борт", new Vector3(0.64f, 0.15f, 0), new Vector3(0.08f, 0.3f, 4.36f), blockM, bed, null, true, 0.012f);
            Block("Борт", new Vector3(0, 0.15f, -2.14f), new Vector3(1.2f, 0.3f, 0.08f), blockM, bed, null, true, 0.012f);
            Block("Борт", new Vector3(0, 0.15f, 2.14f), new Vector3(1.2f, 0.3f, 0.08f), blockM, bed, null, true, 0.012f);
            Plant("tomato", new Vector3(0, 0.24f, -1.4f), 30, 7, bed);
            Plant("tomato", new Vector3(0, 0.24f, 0f), 120, 15, bed);
            Plant("tomato", new Vector3(0, 0.24f, 1.4f), 210, 23, bed);

            var rnd = new System.Random(5);
            float R() => (float)rnd.NextDouble();
            // ромашки
            var daisies = new GameObject("Ромашки").transform; daisies.SetParent(world, false); daisies.localPosition = new Vector3(3.0f, 0, 1.8f);
            for (int i = 0; i < 12; i++) { float a = i * 2.4f, r = 0.2f + 1.0f * Mathf.Sqrt(R()); Plant("daisy", new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), R() * 360, 100 + i, daisies); }
            // злаки
            var wheat = new GameObject("Злаки").transform; wheat.SetParent(world, false); wheat.localPosition = new Vector3(5.0f, 0, -2.8f);
            for (int i = 0; i < 18; i++) Plant("wheat", new Vector3((i % 6) * 0.38f + R() * 0.16f - 1f, 0, (i / 6) * 0.42f + R() * 0.16f), R() * 360, 200 + i, wheat);
            // полевые цветы у стены
            var flowers = new GameObject("Полевые цветы").transform; flowers.SetParent(world, false);
            foreach (var (x, z, s) in new[] { (-3.7f, -5.3f, 5), (-1.05f, -5.45f, 9), (1.1f, -5.35f, 13), (3.6f, -5.2f, 17), (-2.9f, -4.6f, 21), (2.7f, -4.7f, 25) })
                Plant("wildflower", new Vector3(x, 0, z), R() * 360, s, flowers);
            // берёзы по краям
            var trees = new GameObject("Берёзы").transform; trees.SetParent(world, false);
            foreach (var (x, z, s) in new[] { (-7.5f, -4.5f, 7), (7.8f, -6.5f, 3), (-6.8f, 6.5f, 11), (8.2f, 4.2f, 17) })
                Trunk(Plant("tree", new Vector3(x, 0, z), R() * 360, s, trees), 0.12f, 3.5f);
            // кактусы и эхеверии на низком подиуме
            const float podium = 0.2f;
            var desert = new GameObject("Кактусы и эхеверии").transform; desert.SetParent(world, false); desert.localPosition = new Vector3(2.0f, 0, 5.3f);
            Block("Подиум", new Vector3(0, podium / 2, 0.1f), new Vector3(3.6f, podium, 2.3f), blockM, desert);
            Trunk(Plant("cactus", new Vector3(-0.7f, podium, -0.3f), 20, 4, desert), 0.12f, 0.5f);
            Trunk(Plant("cactus", new Vector3(0.6f, podium, 0.4f), 140, 8, desert), 0.12f, 0.5f);
            Trunk(Plant("cactus", new Vector3(1.2f, podium, -0.55f), 260, 12, desert), 0.12f, 0.5f);
            for (int i = 0; i < 7; i++) Plant("succulent", new Vector3(-1.3f + i * 0.4f, podium, 0.75f - (i % 2) * 0.3f + R() * 0.1f), R() * 360, 300 + i, desert);

            // декор демо-стенда: серые блоки, скамьи, наклонённые столбы, далёкие стены в дымке
            var decor = new GameObject("Декор").transform; decor.SetParent(world, false);
            Block("Блок", new Vector3(-5.2f, 0.6f, -10.5f), new Vector3(4f, 1.2f, 2f), blockM, decor);
            Block("Ступень", new Vector3(-2.4f, 0.3f, -10.0f), new Vector3(1.6f, 0.6f, 1.8f), blockM, decor);
            Block("Скамья", new Vector3(4.2f, 0.25f, -9.6f), new Vector3(5.5f, 0.5f, 1.0f), blockM, decor);
            Block("Блок", new Vector3(7.6f, 0.9f, -11.6f), new Vector3(2.2f, 1.8f, 2.2f), blockM, decor);
            Block("Блок", new Vector3(-11.2f, 0.7f, 0.8f), new Vector3(2.2f, 1.4f, 3.2f), blockM, decor);
            Block("Ступень", new Vector3(-9.6f, 0.35f, 3.1f), new Vector3(1.4f, 0.7f, 1.4f), blockM, decor);
            Block("Блок", new Vector3(-11.6f, 1.2f, -3.4f), new Vector3(1.6f, 2.4f, 1.6f), blockM, decor);
            Block("Блок", new Vector3(11.4f, 0.5f, -1.2f), new Vector3(3f, 1f, 1.6f), blockM, decor);
            Block("Блок", new Vector3(11.8f, 1f, 2.4f), new Vector3(1.6f, 2f, 1.6f), blockM, decor);
            Block("Скамья", new Vector3(10.6f, 0.225f, 7.2f), new Vector3(1f, 0.45f, 4.5f), blockM, decor);
            Block("Скамья", new Vector3(-3.6f, 0.225f, 12.8f), new Vector3(5f, 0.45f, 0.9f), blockM, decor);
            Block("Блок", new Vector3(4.8f, 0.6f, 13.4f), new Vector3(2.4f, 1.2f, 2f), blockM, decor);
            Pillar(new Vector3(-8.8f, 0, -13f), 20, 7, 11, tiltM, darkM, decor);
            Pillar(new Vector3(9.6f, 0, -14.5f), -150, 6, 13, tiltM, darkM, decor);
            Pillar(new Vector3(-14.5f, 0, 7.5f), 60, 9, 10, tiltM, darkM, decor);
            Pillar(new Vector3(15.5f, 0, 9.5f), 200, 5, 12, tiltM, darkM, decor);
            Block("Стена вдали", new Vector3(-34, 12, -42), new Vector3(14, 24, 2), farM, decor, Quaternion.Euler(0, 25, 0), false, 0.1f);
            Block("Стена вдали", new Vector3(40, 9, -30), new Vector3(18, 18, 2), farM, decor, Quaternion.Euler(0, -40, 0), false, 0.1f);
            Block("Стена вдали", new Vector3(-46, 8, 18), new Vector3(2, 16, 20), farM, decor, Quaternion.Euler(0, 10, 0), false, 0.1f);
            Block("Стена вдали", new Vector3(36, 14, 42), new Vector3(16, 28, 2), farM, decor, Quaternion.Euler(0, 30, 0), false, 0.1f);

            // ветер
            var wind = new GameObject("Ветер");
            wind.AddComponent<PlantForgeWind>().strength = 0.6f;

            // игрок
            var player = new GameObject("Игрок");
            player.transform.SetPositionAndRotation(new Vector3(0, 0, 8.2f), Quaternion.Euler(0, 180, 0));
            var cc = player.AddComponent<CharacterController>();
            // рост 1.8 м: капсула короче на skinWidth и поднята на него — ноги на земле, макушка на 1.8
            cc.radius = 0.3f; cc.skinWidth = 0.04f; cc.height = 1.8f - cc.skinWidth; cc.center = new Vector3(0, cc.skinWidth + cc.height / 2, 0);
            cc.stepOffset = 0.35f; cc.slopeLimit = 45f;
            var camGo = new GameObject("Камера");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(player.transform, false);
            camGo.transform.localPosition = new Vector3(0, 1.68f, 0);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 500f; cam.fieldOfView = 60f;
            camGo.AddComponent<AudioListener>();
            Type fpc = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                fpc = asm.GetType("PlantForge.Samples.FirstPersonController");
                if (fpc != null) break;
            }
            if (fpc != null) player.AddComponent(fpc);

            string look = PlantForge.Editor.PlantForgeLook.ApplyDemo();
            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenePath)) { list.Insert(0, new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = list.ToArray(); }
            AssetDatabase.SaveAssets();
            return $"garden: {count} plants, controller {(fpc != null ? "ok" : "MISSING")}; {look}";
        }

        /// <summary>Открыть сад, если в текущей сцене нет несохранённых изменений (иначе ничего не трогать).</summary>
        public static string Open()
        {
            var s = EditorSceneManager.GetActiveScene();
            if (s.path == ScenePath) return "already open";
            if (s.isDirty) return $"not opened: '{s.path}' has unsaved changes";
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            return "opened " + ScenePath + " (was '" + s.path + "')";
        }

        /// <summary>Достроить все растения сцены сразу (после перезагрузки скриптов они дособираются постепенно).</summary>
        public static string Ready()
        {
            int n = 0;
            foreach (var gp in Object.FindObjectsByType<GrowingPlant>(FindObjectsSortMode.None))
            { gp.MarkDirty(); gp.Refresh(true); n++; }
            return $"ready: {n} plants";
        }

        /// <summary>Снимок того, что видно во вьюпортах редактора: окно сцены (его камера и размер) и окно игры (его размер).</summary>
        public static string ShotViews(string file)
        {
            var log = new System.Text.StringBuilder();
            var sv = UnityEditor.SceneView.lastActiveSceneView;
            if (sv && sv.camera)
            {
                var c = sv.camera;
                log.Append("scene ").Append(c.pixelWidth).Append('x').Append(c.pixelHeight).Append(": ").Append(Render(c, c.pixelWidth, c.pixelHeight, file + "_scene")).Append("; ");
            }
            var gv = UnityEditor.Handles.GetMainGameViewSize();
            var cam = Camera.main;
            if (cam) log.Append("game ").Append((int)gv.x).Append('x').Append((int)gv.y).Append(": ").Append(Render(cam, Mathf.Max(64, (int)gv.x), Mathf.Max(64, (int)gv.y), file + "_game"));
            return log.ToString();
        }

        static string Render(Camera cam, int w, int h, string file)
        {
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            var prev = RenderTexture.active;
            try
            {
                var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                var path = Path.Combine(Harness.Root, "shots", file + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                return path;
            }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); }
        }

        /// <summary>Снимок с произвольной точки (для сравнения с образцом), камера игрока возвращается на место.</summary>
        public static string ShotFrom(string file, float x, float y, float z, float yaw, float pitch, float fov)
        {
            var cam = Camera.main;
            if (!cam) return "no camera";
            var t = cam.transform;
            var (pos, rot, f) = (t.position, t.rotation, cam.fieldOfView);
            try
            {
                t.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(pitch, yaw, 0));
                cam.fieldOfView = fov;
                return Shot(file);
            }
            finally { t.SetPositionAndRotation(pos, rot); cam.fieldOfView = f; }
        }

        /// <summary>Снимок глазами игрока (в редакторе, без Play).</summary>
        public static string Shot(string file)
        {
            var cam = Camera.main;
            if (!cam) return "no camera";
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(1920, 1080, RenderTextureFormat.ARGB32, 24) { sRGB = true });
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var prev = RenderTexture.active;
            try
            {
                var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                RenderTexture.active = rt;
                var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();
                Directory.CreateDirectory(Path.Combine(Harness.Root, "shots"));
                var path = Path.Combine(Harness.Root, "shots", file + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                return path;
            }
            finally { RenderTexture.active = prev; ShaderUtil.allowAsyncCompilation = async; RenderTexture.ReleaseTemporary(rt); }
        }
    }
}
