// Стенды для художественной проверки растений: серый демо-стенд и уютный стенд с горшками.
// Всё строится в сцене-превью: открытые сцены пользователя не трогаются, свет, фон, туман и постобработка —
// только свои (на время снимка), глобальные настройки графики проекта не меняются.
// Задание — JSON (PFDev/jobs/<имя>.json): сцены (стенд, растения, горшки) и снимки (камера, размер).
//   invoke PFDev.Stand Run <имя>        → PFDev/shots/stand/<имя>/<снимок>.png + отчёт в result.log
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlantForge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PFDev
{
    public static class Stand
    {
        const int Layer = 31;
        static string JobDir => Path.Combine(Harness.Root, "jobs");
        static string OutDir(string job) => Path.Combine(Harness.Root, "shots", "stand", job);

        // ---------- задание ----------
        [Serializable] public class Job { public List<SceneJob> scenes = new List<SceneJob>(); }
        [Serializable] public class SceneJob
        {
            public string look = "gray";            // gray | cozy
            public string furniture = "";           // уютный: "" | table | bench
            public List<PlantJob> plants = new List<PlantJob>();
            public List<ShotJob> shots = new List<ShotJob>();
        }
        [Serializable] public class PlantJob
        {
            public string tag = "p";
            public string species = "tomato";       // id вида или имя ассета
            public string on = "floor";             // floor | table | bench
            public float x, z, yaw;
            public float growth = 1;
            public int seed = 7;
            public float pot = -1;                  // уютный: радиус горшка по верху, м (-1 — по ширине растения, 0 — без горшка)
            public string material = "";            // "" — материал по умолчанию; classic — классический свет 0.6
        }
        [Serializable] public class ShotJob
        {
            public string file = "shot";
            public string mode = "orbit";           // orbit | fit | part | look
            public string plant = "";               // тег растения (orbit, part); fit — через запятую, пусто — все
            public float dist = 1.5f, height = -1, yaw = 180, pitch = 10, aim = 0.5f;
            public float[] pos = new float[0], target = new float[0];
            public string part = "", pick = "front";
            public float radius = 0.08f, margin = 1.08f;
            public float fov = 60;
            public int w = 1600, h = 1200, ss = 2, lod = -1;
        }

        // ---------- сцена-стенд ----------
        sealed class Set : IDisposable
        {
            public Scene scene;
            public Camera cam;
            public readonly List<Object> owned = new List<Object>();
            public readonly Dictionary<string, GrowingPlant> plants = new Dictionary<string, GrowingPlant>();
            public float tableY = 0.75f, benchY = 0.4f;
            Material classic, classicImp;
            // классический свет Plant Forge 0.6: та же модель и те же числа, что раньше
            public Material Classic(bool imp)
            {
                if (imp ? classicImp : classic) return imp ? classicImp : classic;
                var m = Own(new Material(GrowingPlant.DefaultMaterial(imp)) { name = "classic" });
                m.SetFloat("_PFClassic", 1f);
                m.SetFloat("_ShadowLift", 0.3f);
                m.SetColor("_ShadowTint", new Color(0.8f, 0.8f, 1f, 1f));
                if (imp) classicImp = m; else classic = m;
                return m;
            }
            bool overridden;
            readonly Vector4 windPrev;

            public Set()
            {
                windPrev = Shader.GetGlobalVector("_PFWind");
                scene = EditorSceneManager.NewPreviewScene();
                Unsupported.SetOverrideLightingSettings(scene);
                overridden = true;
                Shader.SetGlobalVector("_PFWind", Vector4.zero);   // без ветра: снимки повторяемы
            }
            public T Own<T>(T o) where T : Object { owned.Add(o); return o; }
            public GameObject Go(string name, Transform parent = null)
            {
                var go = new GameObject(name) { layer = Layer };
                SceneManager.MoveGameObjectToScene(go, scene);
                if (parent) go.transform.SetParent(parent, false);
                return go;
            }
            public void Dispose()
            {
                foreach (var o in owned) if (o) Object.DestroyImmediate(o);
                if (overridden) Unsupported.RestoreOverrideLightingSettings();
                EditorSceneManager.ClosePreviewScene(scene);
                Shader.SetGlobalVector("_PFWind", windPrev);
            }
        }

        /// <summary>Открытые сцены и есть ли в них несохранённое (перед проверками, которым нужна своя сцена).</summary>
        public static string Info()
        {
            var parts = new List<string>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var sc = SceneManager.GetSceneAt(i);
                parts.Add($"{(string.IsNullOrEmpty(sc.path) ? "(без файла)" : sc.path)}{(sc.isDirty ? " [не сохранена]" : "")}{(sc == SceneManager.GetActiveScene() ? " [активная]" : "")}");
            }
            return "SCENES: " + string.Join("; ", parts) + (EditorApplication.isPlaying ? " [Play Mode]" : "");
        }

        /// <summary>Открыть сцену, только если в открытых нет несохранённого (чужую работу не трогаем).</summary>
        public static string Open(string path)
        {
            if (EditorApplication.isPlaying) return "stop play mode first";
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return "refused: unsaved scene " + SceneManager.GetSceneAt(i).path;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            return "opened " + path;
        }

        public static string Run(string job)
        {
            if (EditorApplication.isPlaying) return "stop play mode first";
            string path = Path.Combine(JobDir, job + ".json");
            if (!File.Exists(path)) return "no job " + path;
            var J = JsonUtility.FromJson<Job>(File.ReadAllText(path));
            string outDir = OutDir(job);
            Directory.CreateDirectory(outDir);
            var log = new List<string> { $"STAND {job}: {J.scenes.Count} scenes" };
            var t0 = DateTime.Now;
            int si = 0;
            foreach (var sj in J.scenes)
            {
                si++;
                try
                {
                    using (var S = new Set())
                    {
                        if (sj.look == "cozy") Cozy(S, sj); else Gray(S);
                        foreach (var pj in sj.plants)
                        {
                            var gp = AddPlant(S, sj, pj);
                            if (gp) log.Add($"  [{si}] {pj.tag}: {gp.species.name} #{pj.seed} рост {pj.growth:0.##} — треуг. {gp.Triangles(0)}/{gp.Triangles(1)}/{gp.Triangles(2)}/{gp.Triangles(3)}");
                            else log.Add($"  [{si}] {pj.tag}: вид «{pj.species}» не найден");
                        }
                        foreach (var sh in sj.shots)
                        {
                            try { log.Add($"  [{si}] {Shoot(S, sj, sh, outDir)}"); }
                            catch (Exception e) { log.Add($"  [{si}] {sh.file}: ERROR {e.Message}"); }
                        }
                    }
                }
                catch (Exception e) { log.Add($"  [{si}] ERROR {e}"); }
            }
            log.Add($"  {(DateTime.Now - t0).TotalSeconds:0.0} s");
            return string.Join("\n", log);
        }

        // ---------- свет ----------
        static SphericalHarmonicsL2 Gradient(Color sky, Color equator, Color ground, float k = 1f)
        {
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(equator.linear * k);
            sh.AddDirectionalLight(Vector3.up, (sky.linear - equator.linear) * k, 1f);
            sh.AddDirectionalLight(Vector3.down, (ground.linear - equator.linear) * k, 1f);
            return sh;
        }

        static Light Sun(Set S, string name, Color c, float intensity, Vector3 euler, bool shadows)
        {
            var go = S.Go(name);
            go.transform.rotation = Quaternion.Euler(euler);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = c;
            l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 1f;
            return l;
        }

        static void Post(Set S, VolumeProfile profile)
        {
            var go = S.Go("Постобработка");
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = 100;
            v.sharedProfile = profile;
        }

        static void Camera(Set S)
        {
            var go = S.Go("Камера");
            var cam = go.AddComponent<Camera>();
            cam.scene = S.scene;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 400f;
            var d = cam.GetUniversalAdditionalCameraData();
            d.renderPostProcessing = true;
            d.renderShadows = true;
            d.dithering = true;
            d.antialiasing = AntialiasingMode.None;      // сглаживание — рендером в 2× и уменьшением
            d.volumeLayerMask = 1 << Layer;
            d.volumeTrigger = go.transform;
            S.cam = cam;
        }

        // серый демо-стенд: как «Серый демо-стенд» Plant Forge (пол с сеткой, фон-пустота, низкое солнце, туман)
        static void Gray(Set S)
        {
            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>("Assets/Plant Forge/Look/Фон-пустота.mat");
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = Gradient(PlantForge.Editor.PlantForgeLook.Demo.AmbientSky, PlantForge.Editor.PlantForgeLook.Demo.AmbientEquator, PlantForge.Editor.PlantForgeLook.Demo.AmbientGround);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = PlantForge.Editor.PlantForgeLook.Demo.Horizon;
            RenderSettings.fogDensity = PlantForge.Editor.PlantForgeLook.Demo.FogDensity;
            var sun = Sun(S, "Солнце", PlantForge.Editor.PlantForgeLook.Demo.SunColor, PlantForge.Editor.PlantForgeLook.Demo.SunIntensity, PlantForge.Editor.PlantForgeLook.Demo.SunEuler, true);
            RenderSettings.sun = sun;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.layer = Layer;
            SceneManager.MoveGameObjectToScene(floor, S.scene);
            floor.transform.localScale = new Vector3(20, 1, 20);
            floor.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Plant Forge/Look/Сетка — пол.mat");
            Post(S, AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Plant Forge/Look/Серый демо-стенд.asset"));
            Camera(S);
        }

        // уютный стенд: светлая комната без потолка, тёплое солнце сбоку, мягкое небо, деревянный стол или скамья, горшки
        static void Cozy(Set S, SceneJob sj)
        {
            var skyMat = S.Own(new Material(Shader.Find("PlantForge/Backdrop")));
            skyMat.SetColor("_TopColor", new Color(0.78f, 0.84f, 0.92f));
            skyMat.SetColor("_HorizonColor", new Color(0.93f, 0.91f, 0.87f));
            skyMat.SetColor("_BottomColor", new Color(0.80f, 0.76f, 0.70f));
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = Gradient(new Color(0.80f, 0.86f, 0.95f), new Color(0.74f, 0.72f, 0.68f), new Color(0.55f, 0.47f, 0.39f), 0.95f);
            RenderSettings.fog = false;
            var sun = Sun(S, "Солнце", new Color(1f, 0.92f, 0.80f), 1.55f, new Vector3(36f, 140f, 0f), true);
            RenderSettings.sun = sun;
            Sun(S, "Заполнение", new Color(0.80f, 0.87f, 1f), 0.28f, new Vector3(25f, -60f, 0f), false);

            var wood = Lit(S, new Color(0.80f, 0.67f, 0.50f), 0.32f, Grain(S, 0.06f));
            var floorMat = Lit(S, new Color(0.60f, 0.51f, 0.42f), 0.22f, Grain(S, 0.05f));
            var wallMat = Lit(S, new Color(0.80f, 0.78f, 0.74f), 0.08f, null);
            Box(S, "Пол", new Vector3(0, -0.05f, 0), new Vector3(12, 0.1f, 12), floorMat, true);
            float R = 4.2f, Hh = 4.2f;
            Box(S, "Потолок", new Vector3(0, Hh, 0), new Vector3(2 * R, 0.1f, 2 * R), wallMat, false);   // тени не отбрасывает: солнце светит сквозь
            Box(S, "Стена N", new Vector3(0, Hh / 2, -R), new Vector3(2 * R, Hh, 0.1f), wallMat, false);
            Box(S, "Стена S", new Vector3(0, Hh / 2, R), new Vector3(2 * R, Hh, 0.1f), wallMat, false);
            Box(S, "Стена W", new Vector3(-R, Hh / 2, 0), new Vector3(0.1f, Hh, 2 * R), wallMat, false);
            Box(S, "Стена E", new Vector3(R, Hh / 2, 0), new Vector3(0.1f, Hh, 2 * R), wallMat, false);
            if (sj.furniture == "table")
            {
                float y = S.tableY;
                Box(S, "Столешница", new Vector3(0, y - 0.02f, 0), new Vector3(1.8f, 0.04f, 0.9f), wood, true);
                foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
                    Box(S, "Ножка", new Vector3(sx * 0.82f, (y - 0.04f) / 2, sz * 0.38f), new Vector3(0.05f, y - 0.04f, 0.05f), wood, true);
            }
            if (sj.furniture == "bench")
            {
                float y = S.benchY;
                Box(S, "Скамья", new Vector3(0, y - 0.03f, 0), new Vector3(2.8f, 0.06f, 0.75f), wood, true);
                foreach (var sx in new[] { -1.25f, 0f, 1.25f })
                    Box(S, "Опора", new Vector3(sx, (y - 0.06f) / 2, 0), new Vector3(0.06f, y - 0.06f, 0.6f), wood, true);
            }
            var prof = S.Own(ScriptableObject.CreateInstance<VolumeProfile>());
            prof.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
            var ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.05f);
            ca.contrast.Override(6f);
            ca.saturation.Override(6f);
            prof.Add<WhiteBalance>(true).temperature.Override(4f);
            var bl = prof.Add<Bloom>(true);
            bl.threshold.Override(1f); bl.intensity.Override(0.12f); bl.scatter.Override(0.6f);
            var vg = prof.Add<Vignette>(true);
            vg.intensity.Override(0.16f); vg.smoothness.Override(0.5f);
            Post(S, prof);
            Camera(S);
        }

        static Material Lit(Set S, Color c, float smooth, Texture2D tex)
        {
            var m = S.Own(new Material(Shader.Find("Universal Render Pipeline/Lit")));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            if (tex) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", new Vector2(2, 2)); }
            return m;
        }

        // едва заметные волокна дерева: светлота ±amp вдоль одной оси
        static Texture2D Grain(Set S, float amp)
        {
            var t = S.Own(new Texture2D(256, 256, TextureFormat.RGBA32, true, false) { wrapMode = TextureWrapMode.Repeat });
            var px = new Color32[256 * 256];
            var rnd = new System.Random(5);
            var row = new float[256];
            for (int y = 0; y < 256; y++) row[y] = (float)rnd.NextDouble();
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    float g = 0.5f + 0.5f * Mathf.Sin(y * 0.35f + Mathf.Sin(x * 0.02f + row[y] * 2f) * 2.2f);
                    float v = 1f - amp + amp * 2f * (0.6f * g + 0.4f * row[(y + x / 64) & 255]);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
                    px[y * 256 + x] = new Color32(b, b, b, 255);
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        static GameObject Box(Set S, string name, Vector3 c, Vector3 size, Material m, bool shadows)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = Layer;
            SceneManager.MoveGameObjectToScene(go, S.scene);
            go.transform.position = c;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        // ---------- горшок ----------
        // профиль (r, y) по кругу; углы профиля — жёсткие (у каждого отрезка свои вершины)
        static Mesh Revolve(Set S, IList<Vector2> prof, int segs)
        {
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var tris = new List<int>();
            for (int k = 0; k + 1 < prof.Count; k++)
            {
                Vector2 a = prof[k], b = prof[k + 1];
                Vector2 t = (b - a).normalized, n2 = new Vector2(t.y, -t.x);
                int base0 = vs.Count;
                for (int s = 0; s <= segs; s++)
                {
                    float ph = s * Mathf.PI * 2f / segs;
                    float cx = Mathf.Cos(ph), sz = Mathf.Sin(ph);
                    vs.Add(new Vector3(a.x * cx, a.y, a.x * sz)); ns.Add(new Vector3(n2.x * cx, n2.y, n2.x * sz));
                    vs.Add(new Vector3(b.x * cx, b.y, b.x * sz)); ns.Add(new Vector3(n2.x * cx, n2.y, n2.x * sz));
                }
                for (int s = 0; s < segs; s++)
                {
                    int i0 = base0 + s * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                    tris.AddRange(new[] { i0, i1, i2, i2, i1, i3 });
                }
            }
            var m = S.Own(new Mesh());
            m.SetVertices(vs); m.SetNormals(ns); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        // терракотовый горшок с бортиком и землёй; возвращает высоту поверхности земли от дна
        static float Pot(Set S, Vector3 at, float rTop)
        {
            float h = rTop * 1.75f, rBot = rTop * 0.72f, lip = rTop * 0.16f, lipT = rTop * 0.07f, wall = rTop * 0.07f;
            float soil = h - rTop * 0.16f;
            var outer = new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(rBot, 0), new Vector2(rTop, h - lip), new Vector2(rTop + lipT, h - lip),
                new Vector2(rTop + lipT, h), new Vector2(rTop + lipT - wall, h), new Vector2(rTop - wall * 0.6f, soil),
            };
            var clay = new Color(0.74f, 0.45f, 0.31f);
            var potGo = S.Go("Горшок");
            potGo.transform.position = at;
            potGo.AddComponent<MeshFilter>().sharedMesh = Revolve(S, outer, 64);
            potGo.AddComponent<MeshRenderer>().sharedMaterial = Lit(S, clay, 0.12f, null);
            var soilGo = S.Go("Земля", potGo.transform);
            soilGo.AddComponent<MeshFilter>().sharedMesh = Revolve(S, new List<Vector2> { new Vector2(rTop - wall * 0.6f, soil), new Vector2(0, soil + rTop * 0.03f) }, 48);
            soilGo.AddComponent<MeshRenderer>().sharedMaterial = Lit(S, new Color(0.24f, 0.17f, 0.12f), 0.05f, Grain(S, 0.18f));
            return soil;
        }

        // ---------- растения ----------
        static GrowingPlant AddPlant(Set S, SceneJob sj, PlantJob pj)
        {
            var sp = Shots.Find(pj.species);
            if (!sp) return null;
            float y = pj.on == "table" ? S.tableY : pj.on == "bench" ? S.benchY : 0f;
            var basePos = new Vector3(pj.x, y, pj.z);
            var go = new GameObject("PF " + sp.name) { hideFlags = HideFlags.DontSave, layer = Layer };
            S.owned.Add(go);
            go.transform.SetPositionAndRotation(basePos, Quaternion.Euler(0, pj.yaw, 0));
            var gp = go.AddComponent<GrowingPlant>();
            gp.findWall = false;
            gp.species = sp;
            gp.seed = pj.seed;
            gp.growth = pj.growth;
            gp.support = GrowingPlant.SupportMode.None;
            if (pj.material == "classic") { gp.material = S.Classic(false); gp.impostorMaterial = S.Classic(true); }
            gp.Refresh(true);
            SceneManager.MoveGameObjectToScene(go, S.scene);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            if (sj.look == "cozy" && pj.pot != 0)
            {
                float r = pj.pot;
                if (r < 0)
                {
                    // горшок — по взрослому растению: на всех стадиях роста он один и тот же
                    var a = Builder.MeasurePlant(gp.Instance, gp.Instance.days, null);
                    float wAdult = (float)Math.Max(a.max.x - a.min.x, a.max.z - a.min.z);
                    r = Mathf.Clamp(wAdult * 0.3f, 0.065f, 0.19f);
                }
                float soil = Pot(S, basePos, r);
                go.transform.position = basePos + Vector3.up * soil;
            }
            S.plants[pj.tag] = gp;
            return gp;
        }

        static Bounds BoundsOf(GrowingPlant p)
        {
            var m = p.GetMesh(0);
            var b = new Bounds(p.transform.position + Vector3.up * 0.05f, Vector3.one * 0.1f);
            if (!m || m.vertexCount == 0) return b;
            bool any = false;
            foreach (var v in m.vertices)
            {
                var w = p.transform.TransformPoint(v);
                if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
            }
            return b;
        }

        static Bounds BoundsOf(IEnumerable<GrowingPlant> ps)
        {
            Bounds b = default; bool any = false;
            foreach (var p in ps) { var bb = BoundsOf(p); if (!any) { b = bb; any = true; } else b.Encapsulate(bb); }
            return b;
        }

        // ---------- снимок ----------
        static string Shoot(Set S, SceneJob sj, ShotJob sh, string outDir)
        {
            var cam = S.cam;
            cam.fieldOfView = sh.fov;
            GrowingPlant gp = null;
            if (!string.IsNullOrEmpty(sh.plant) && sh.mode != "fit") S.plants.TryGetValue(sh.plant, out gp);
            Vector3 pos, target;
            float aspect = (float)sh.w / sh.h;
            if (sh.mode == "look")
            {
                pos = V(sh.pos); target = V(sh.target);
            }
            else if (sh.mode == "fit")
            {
                var tags = string.IsNullOrEmpty(sh.plant) ? S.plants.Keys.ToList() : sh.plant.Split(',').Select(x => x.Trim()).ToList();
                var b = BoundsOf(tags.Where(S.plants.ContainsKey).Select(t => S.plants[t]));
                var rot = Quaternion.Euler(sh.pitch, sh.yaw, 0);
                Vector3 f = rot * Vector3.forward, r = rot * Vector3.right, u = rot * Vector3.up;
                float tv = Mathf.Tan(sh.fov * 0.5f * Mathf.Deg2Rad), th = tv * aspect, dist = 0.1f;
                for (int i = 0; i < 8; i++)
                {
                    var p = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z) - b.center;
                    float x = Vector3.Dot(p, r), y = Vector3.Dot(p, u), z = Vector3.Dot(p, f);
                    dist = Mathf.Max(dist, Mathf.Abs(x) / th - z, Mathf.Abs(y) / tv - z);
                }
                target = b.center;
                pos = b.center - f * dist * sh.margin;
            }
            else if (sh.mode == "part")
            {
                if (!gp) return sh.file + ": no plant " + sh.plant;
                var pts = PartPoints(gp, sh.part);
                if (pts.Count == 0) return sh.file + ": part not found " + sh.part;
                var rot = Quaternion.Euler(sh.pitch, sh.yaw, 0);
                Vector3 fwd = rot * Vector3.forward;
                Vector3 c = sh.pick == "top" ? pts.OrderByDescending(p => p.y).First()
                          : sh.pick == "front" ? pts.OrderBy(p => Vector3.Dot(p, fwd)).First()
                          : sh.pick == "low" ? pts.OrderBy(p => p.y).First()
                          : pts.OrderBy(p => p.y).ElementAt(pts.Count / 2);
                float tv = Mathf.Tan(sh.fov * 0.5f * Mathf.Deg2Rad);
                float dist = sh.radius / Mathf.Min(tv, tv * aspect);
                target = c;
                pos = c - fwd * dist;
            }
            else
            {
                if (!gp) return sh.file + ": no plant " + sh.plant;
                var b = BoundsOf(gp);
                var c = new Vector3(gp.transform.position.x, Mathf.Lerp(b.min.y, b.max.y, sh.aim), gp.transform.position.z);
                float ya = sh.yaw * Mathf.Deg2Rad;
                // направление взгляда; yaw 180 — камера на +z и смотрит к −z (как в Studio и «fit»)
                var dir = new Vector3(Mathf.Sin(ya), 0, Mathf.Cos(ya));
                pos = c - dir * sh.dist;
                pos.y = sh.height >= 0 ? sh.height : c.y;
                target = c;
            }
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(target - pos, Vector3.up);
            var lodInfo = new List<string>();
            foreach (var p in S.plants.Values) { p.LodGroup.ForceLOD(sh.lod); if (sh.lod < 0) lodInfo.Add(LodFor(p, cam)); }
            var tex = Render(cam, sh.w, sh.h, Mathf.Clamp(sh.ss, 1, 3));
            foreach (var p in S.plants.Values) p.LodGroup.ForceLOD(-1);
            string file = Path.Combine(outDir, sh.file + ".png");
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            float d = Vector3.Distance(pos, target);
            return $"{sh.file}: камера {pos.x:0.00},{pos.y:0.00},{pos.z:0.00} → {d:0.00} м, fov {sh.fov:0}{(lodInfo.Count > 0 ? ", " + string.Join(" ", lodInfo) : ", LOD" + sh.lod)}";
        }

        static Vector3 V(float[] a) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;

        // какой уровень выберет LODGroup для этой камеры (по доле высоты экрана)
        static string LodFor(GrowingPlant p, Camera cam)
        {
            var lg = p.LodGroup;
            var lods = lg.GetLODs();
            float size = lg.size * Mathf.Max(Mathf.Abs(p.transform.lossyScale.x), Mathf.Abs(p.transform.lossyScale.y), Mathf.Abs(p.transform.lossyScale.z));
            var center = p.transform.TransformPoint(lg.localReferencePoint);
            float dist = Vector3.Distance(cam.transform.position, center);
            float rel = size / (2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
            for (int i = 0; i < lods.Length; i++) if (rel >= lods[i].screenRelativeTransitionHeight) return "LOD" + i;
            return "скрыт";
        }

        static List<Vector3> PartPoints(GrowingPlant gp, string partName)
        {
            int pi = -1;
            Schema.Walk(gp.species.Species.root, (p, _, __) => { if (pi < 0 && p.name == partName) pi = gp.Instance.partIndex[p.id]; });
            var pts = new List<Vector3>();
            if (pi < 0) return pts;
            var mesh = gp.GetMesh(0);
            var uv1 = new List<Vector3>();
            mesh.GetUVs(1, uv1);
            var vs = mesh.vertices;
            for (int i = 0; i < vs.Length; i++) if (Mathf.RoundToInt(uv1[i].z) == pi) pts.Add(gp.transform.TransformPoint(vs[i]));
            return pts;
        }

        static Texture2D Render(Camera cam, int w, int h, int ss)
        {
            var big = new RenderTexture(new RenderTextureDescriptor(w * ss, h * ss, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
            var small = new RenderTexture(new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 0) { sRGB = true });
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var prev = RenderTexture.active;
            try
            {
                cam.targetTexture = big;
                cam.aspect = (float)w / h;
                var req = new RenderPipeline.StandardRequest { destination = big };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else cam.Render();
                // уменьшение: каждый шаг — среднее 2×2 (билинейная выборка ровно между пикселями)
                RenderTexture src = big;
                var tmp = new List<RenderTexture>();
                int cw = w * ss, ch = h * ss;
                while (cw > w)
                {
                    cw = Mathf.Max(w, cw / 2); ch = Mathf.Max(h, ch / 2);
                    var dst = cw == w ? small : RenderTexture.GetTemporary(new RenderTextureDescriptor(cw, ch, RenderTextureFormat.ARGB32, 0) { sRGB = true });
                    if (dst != small) tmp.Add(dst);
                    src.filterMode = FilterMode.Bilinear;
                    Graphics.Blit(src, dst);
                    src = dst;
                }
                if (ss == 1) Graphics.Blit(big, small);
                RenderTexture.active = small;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                foreach (var t in tmp) RenderTexture.ReleaseTemporary(t);
                return tex;
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prev;
                ShaderUtil.allowAsyncCompilation = async;
                big.Release(); Object.DestroyImmediate(big);
                small.Release(); Object.DestroyImmediate(small);
            }
        }
    }
}
