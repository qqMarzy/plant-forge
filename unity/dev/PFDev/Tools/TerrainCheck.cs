// Проверка материала «Сетка — пол (Terrain)»: ландшафт с холмом и тремя дырами строится в сцене-превью
// (открытые сцены не трогаются), снимается с «Draw Instanced» и без; рядом — плита с обычным «Сетка — пол».
// Пурпурный фон виден только сквозь дыры. Снимки — PFDev/shots/terrain/terrain-<метка>-<режим>.png.
//   invoke PFDev.TerrainCheck Run <метка>
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PFDev
{
    public static class TerrainCheck
    {
        const string TerrainMat = "Assets/Plant Forge/Look/Сетка — пол (Terrain).mat";
        const string FloorMat = "Assets/Plant Forge/Look/Сетка — пол.mat";
        static string Dir => Path.Combine(Harness.Root, "shots", "terrain");

        public static string Run(string tag)
        {
            if (EditorApplication.isPlaying) return "stop play mode first";
            Directory.CreateDirectory(Dir);
            var log = new List<string> { $"TERRAIN CHECK [{tag}]" };
            var scene = EditorSceneManager.NewPreviewScene();
            TerrainData td = null;
            var rt = new RenderTexture(new RenderTextureDescriptor(1600, 1000, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
            try
            {
                // ландшафт 16×16 м: холм до 3.3 м (склоны до ~54°), дыры — прямоугольная, круглая и на склоне холма
                const int res = 129;
                td = new TerrainData { heightmapResolution = res };
                td.size = new Vector3(16, 6, 16);
                var h = new float[res, res];
                for (int y = 0; y < res; y++)
                    for (int x = 0; x < res; x++)
                    {
                        float u = x / (res - 1f), v = y / (res - 1f);
                        float d = Mathf.Sqrt((u - 0.72f) * (u - 0.72f) + (v - 0.68f) * (v - 0.68f));
                        h[y, x] = 0.55f * Mathf.SmoothStep(1f, 0f, d / 0.22f);
                    }
                td.SetHeights(0, 0, h);
                int hr = td.holesResolution;
                var holes = new bool[hr, hr];
                for (int y = 0; y < hr; y++)
                    for (int x = 0; x < hr; x++)
                    {
                        float u = (x + 0.5f) / hr, v = (y + 0.5f) / hr;
                        bool rect = u > 0.18f && u < 0.38f && v > 0.2f && v < 0.32f;
                        bool circ = (u - 0.3f) * (u - 0.3f) + (v - 0.62f) * (v - 0.62f) < 0.07f * 0.07f;
                        // на склоне холма, обращённом к камере: сквозь неё луч уходит под ландшафт — виден фон
                        bool slope = (u - 0.72f) * (u - 0.72f) + (v - 0.55f) * (v - 0.55f) < 0.035f * 0.035f;
                        holes[y, x] = !(rect || circ || slope);   // true — поверхность, false — дыра
                    }
                td.SetHoles(0, 0, holes);

                var tgo = Terrain.CreateTerrainGameObject(td);
                SceneManager.MoveGameObjectToScene(tgo, scene);
                var terrain = tgo.GetComponent<Terrain>();
                var mat = AssetDatabase.LoadAssetAtPath<Material>(TerrainMat);
                if (mat) terrain.materialTemplate = mat;
                log.Add($"terrain material: {(mat ? mat.name + " / " + mat.shader.name : "(нет — материал по умолчанию)")}; holes {hr}×{hr}");

                var floorMat = AssetDatabase.LoadAssetAtPath<Material>(FloorMat);
                var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                SceneManager.MoveGameObjectToScene(plane, scene);
                plane.transform.position = new Vector3(-5.5f, 0, 8f);
                if (floorMat) plane.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

                var sun = new GameObject("Солнце").AddComponent<Light>();
                SceneManager.MoveGameObjectToScene(sun.gameObject, scene);
                sun.type = LightType.Directional;
                sun.intensity = 1.5f;
                sun.color = new Color(1f, 0.96f, 0.9f);
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(42, 150, 0);

                var cam = new GameObject("Камера").AddComponent<Camera>();
                SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
                cam.scene = scene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(1, 0, 1, 1);
                cam.fieldOfView = 50;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200;
                cam.transform.position = new Vector3(4f, 14f, -3f);
                cam.transform.LookAt(new Vector3(5f, 0f, 8f));
                cam.targetTexture = rt;   // экранные точки проб — в пикселях снимка

                var probes = new (string name, Vector3 world, bool hole)[]
                {
                    ("прямоугольная дыра", W(td, 0.28f, 0.26f), true),
                    ("круглая дыра", W(td, 0.30f, 0.62f), true),
                    ("дыра на склоне", W(td, 0.72f, 0.55f), true),
                    ("земля", W(td, 0.28f, 0.45f), false),
                    ("вершина холма", W(td, 0.72f, 0.68f), false),
                    ("склон холма", W(td, 0.62f, 0.70f), false),
                    ("плита «Сетка — пол»", new Vector3(-5.5f, 0, 6f), false),
                };
                foreach (bool inst in new[] { true, false })
                {
                    terrain.drawInstanced = inst;
                    terrain.Flush();
                    var tex = Render(cam);
                    int ok = 0;
                    var res2 = new List<string>();
                    foreach (var pr in probes)
                    {
                        var sp = cam.WorldToScreenPoint(pr.world);
                        var c = tex.GetPixel(Mathf.RoundToInt(sp.x), Mathf.RoundToInt(sp.y));
                        bool bg = c.r > 0.9f && c.g < 0.1f && c.b > 0.9f;
                        bool pass = bg == pr.hole;
                        if (pass) ok++;
                        res2.Add($"{pr.name}: {(bg ? "фон" : "поверхность")} {(pass ? "✔" : "✘")}");
                    }
                    log.Add($"drawInstanced={inst}: {ok}/{probes.Length} — {string.Join(", ", res2)}");
                    File.WriteAllBytes(Path.Combine(Dir, $"terrain-{tag}-{(inst ? "instanced" : "plain")}.png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                }
            }
            catch (Exception e) { log.Add("ERROR " + e); }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                if (td) Object.DestroyImmediate(td);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            return string.Join("\n  ", log);
        }

        // точка на поверхности ландшафта по долям (u, v)
        static Vector3 W(TerrainData td, float u, float v) => new Vector3(u * td.size.x, td.GetInterpolatedHeight(u, v), v * td.size.z);

        static Texture2D Render(Camera cam)
        {
            var rt = cam.targetTexture;
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var prev = RenderTexture.active;
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = prev;
                ShaderUtil.allowAsyncCompilation = async;
            }
        }
    }
}
