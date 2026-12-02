// Сцена-сад для прогулки от первого лица: все виды, грядка растущих томатов, стена с плющом, игрок.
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

        static Material Mat(string name, Color c, float smooth = 0.08f)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Scenes", "Сад");
            string p = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(m);
            return m;
        }

        static GameObject Box(string name, Vector3 pos, Vector3 size, Material m, Transform parent, bool collider = true, PrimitiveType t = PrimitiveType.Cube)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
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

            var world = new GameObject("Сад").transform;
            var soil = Mat("Земля", new Color(0.45f, 0.36f, 0.27f), 0.04f);
            var lawn = Mat("Газон", new Color(0.37f, 0.5f, 0.25f), 0.05f);
            var sand = Mat("Песок", new Color(0.8f, 0.7f, 0.52f), 0.05f);
            var bedSoil = Mat("Грядка", new Color(0.33f, 0.25f, 0.19f), 0.03f);
            var wood = Mat("Дерево", new Color(0.62f, 0.45f, 0.3f), 0.15f);
            var plaster = Mat("Стена", new Color(0.86f, 0.8f, 0.72f), 0.1f);

            Box("Земля", Vector3.zero, new Vector3(8, 1, 8), soil, world, true, PrimitiveType.Plane);
            Box("Газон", new Vector3(0, 0.01f, -0.5f), new Vector3(1.0f, 1, 0.8f), lawn, world, false, PrimitiveType.Plane);
            Box("Песок", new Vector3(2.0f, 0.012f, 5.3f), new Vector3(0.36f, 1, 0.3f), sand, world, false, PrimitiveType.Plane);

            // стена с плющом
            var wallT = new GameObject("Стена с плющом").transform;
            wallT.SetParent(world, false);
            wallT.localPosition = new Vector3(0, 0, -6);
            Box("Стена", new Vector3(0, 1.3f, -0.18f - 0.125f), new Vector3(6.4f, 2.6f, 0.25f), plaster, wallT);
            Box("Карниз", new Vector3(0, 2.65f, -0.18f - 0.125f), new Vector3(6.6f, 0.1f, 0.4f), wood, wallT);
            Plant("vine", new Vector3(-2.1f, 0, 0), 0, 7, wallT, 1, true);
            Plant("vine", new Vector3(0f, 0, 0), 0, 12, wallT, 1, true);
            Plant("vine", new Vector3(2.1f, 0, 0), 0, 21, wallT, 1, true);

            // грядка: томаты
            var bed = new GameObject("Грядка с томатами").transform;
            bed.SetParent(world, false);
            bed.localPosition = new Vector3(-4.2f, 0, 0.8f);
            Box("Земля грядки", new Vector3(0, 0.12f, 0), new Vector3(1.2f, 0.24f, 4.2f), bedSoil, bed);
            Box("Борт", new Vector3(-0.64f, 0.15f, 0), new Vector3(0.08f, 0.3f, 4.3f), wood, bed);
            Box("Борт", new Vector3(0.64f, 0.15f, 0), new Vector3(0.08f, 0.3f, 4.3f), wood, bed);
            Box("Борт", new Vector3(0, 0.15f, -2.14f), new Vector3(1.36f, 0.3f, 0.08f), wood, bed);
            Box("Борт", new Vector3(0, 0.15f, 2.14f), new Vector3(1.36f, 0.3f, 0.08f), wood, bed);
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
            // кактусы и эхеверии на песке
            var desert = new GameObject("Кактусы и эхеверии").transform; desert.SetParent(world, false); desert.localPosition = new Vector3(2.0f, 0, 5.3f);
            Trunk(Plant("cactus", new Vector3(-0.7f, 0, -0.3f), 20, 4, desert), 0.12f, 0.5f);
            Trunk(Plant("cactus", new Vector3(0.6f, 0, 0.4f), 140, 8, desert), 0.12f, 0.5f);
            Trunk(Plant("cactus", new Vector3(1.2f, 0, -0.55f), 260, 12, desert), 0.12f, 0.5f);
            for (int i = 0; i < 7; i++) Plant("succulent", new Vector3(-1.3f + i * 0.4f, 0, 0.75f - (i % 2) * 0.3f + R() * 0.1f), R() * 360, 300 + i, desert);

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

            string look = PlantForge.Editor.PlantForgeLook.Apply();
            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenePath)) { list.Insert(0, new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = list.ToArray(); }
            AssetDatabase.SaveAssets();
            return $"garden: {count} plants, controller {(fpc != null ? "ok" : "MISSING")}; {look}";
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
