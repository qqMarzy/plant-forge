// Plant Forge · 3D-просмотр в окне конструктора: своя маленькая сцена (земля, стена, свет)
// и настоящее растение GrowingPlant с четырьмя уровнями детализации.
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PlantForge.Editor
{
    public sealed class PlantPreview : IDisposable
    {
        readonly PreviewRenderUtility pru;
        readonly GameObject plantGo, ground, wall;
        readonly PlantSpecies temp;
        readonly Material groundMat, wallMat;
        public GrowingPlant Plant { get; }
        public float yaw = 200, pitch = 10, distance = 3;
        public Vector3 pivot = new Vector3(0, 0.6f, 0);
        public int forcedLod = -1;          // −1 — по расстоянию
        public int ShownLod { get; private set; }
        const float Fov = 30;

        public PlantPreview()
        {
            pru = new PreviewRenderUtility();
            var cam = pru.camera;
            cam.fieldOfView = Fov;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.56f, 0.62f, 0.66f);
            cam.allowMSAA = true;
            var sun = pru.lights[0];
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.transform.rotation = Quaternion.Euler(45, 150, 0);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            var fill = pru.lights[1];
            fill.intensity = 0.3f;
            fill.color = new Color(0.8f, 0.88f, 1f);
            fill.transform.rotation = Quaternion.Euler(25, -40, 0);
            pru.ambientColor = new Color(0.45f, 0.48f, 0.52f);

            temp = ScriptableObject.CreateInstance<PlantSpecies>();
            temp.hideFlags = HideFlags.HideAndDontSave;
            temp.name = "Plant Forge Preview";

            plantGo = EditorUtility.CreateGameObjectWithHideFlags("Plant Forge Preview", HideFlags.HideAndDontSave);
            Plant = plantGo.AddComponent<GrowingPlant>();
            Plant.findWall = false;
            pru.AddSingleGO(plantGo);

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            groundMat = new Material(lit) { hideFlags = HideFlags.HideAndDontSave };
            groundMat.SetColor("_BaseColor", new Color(0.5f, 0.45f, 0.38f));
            groundMat.SetFloat("_Smoothness", 0.1f);
            wallMat = new Material(lit) { hideFlags = HideFlags.HideAndDontSave };
            wallMat.SetColor("_BaseColor", new Color(0.78f, 0.75f, 0.7f));
            wallMat.SetFloat("_Smoothness", 0.1f);

            ground = Prim(PrimitiveType.Quad, "Ground", groundMat);
            ground.transform.rotation = Quaternion.Euler(90, 0, 0);
            ground.transform.localScale = new Vector3(60, 60, 1);
            wall = Prim(PrimitiveType.Cube, "Wall", wallMat);
            wall.SetActive(false);
        }

        GameObject Prim(PrimitiveType t, string name, Material m)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = "Plant Forge Preview " + name;
            g.hideFlags = HideFlags.HideAndDontSave;
            var col = g.GetComponent<Collider>();
            if (col) Object.DestroyImmediate(col);
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
            pru.AddSingleGO(g);
            return g;
        }

        public void SetJson(string json)
        {
            temp.Json = json;
            if (Plant.species != temp) Plant.species = temp;
        }
        public void SetWall(bool on, float distance)
        {
            Plant.support = on ? GrowingPlant.SupportMode.Wall : GrowingPlant.SupportMode.None;
            Plant.wallDistance = distance;
            wall.SetActive(on);
        }

        /// <summary>Собрать устаревшие уровни: сначала видимый. true — что-то пересобрано.</summary>
        public bool Tick()
        {
            Plant.preferredLod = ShownLod;
            if (!Plant.species) return false;
            bool had = Plant.HasDirtyLods;
            Plant.Refresh(false);
            return had || Plant.HasDirtyLods;
        }

        public Bounds PlantBounds()
        {
            var b = new Bounds(Vector3.up * 0.3f, Vector3.one * 0.3f);
            bool any = false;
            foreach (var r in plantGo.GetComponentsInChildren<MeshRenderer>())
            {
                var m = r.GetComponent<MeshFilter>().sharedMesh;
                if (!m || m.vertexCount == 0) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>Навести камеру на растение целиком.</summary>
        public void Frame()
        {
            var b = PlantBounds();
            pivot = b.center;
            float r = Mathf.Max(0.15f, b.extents.magnitude);
            distance = r / Mathf.Sin(Fov * 0.5f * Mathf.Deg2Rad) * 0.92f;
        }

        public Texture Render(Rect r)
        {
            var cam = pru.camera;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            cam.transform.SetPositionAndRotation(pivot - rot * Vector3.forward * distance, rot);
            cam.fieldOfView = Fov;
            cam.nearClipPlane = Mathf.Max(0.005f, distance * 0.01f);
            cam.farClipPlane = distance * 40 + 60;

            if (wall.activeSelf)
            {
                var b = PlantBounds();
                float w = Mathf.Max(4f, b.size.x + 3f), h = Mathf.Max(3f, b.max.y + 1.5f);
                wall.transform.position = new Vector3(b.center.x, h / 2 - 0.01f, -Plant.wallDistance - 0.05f);
                wall.transform.localScale = new Vector3(w, h, 0.1f);
            }

            ShownLod = forcedLod >= 0 ? forcedLod : Plant.LodForCamera(cam);
            if (Plant.LodGroup) Plant.LodGroup.ForceLOD(forcedLod);

            pru.BeginPreview(r, GUIStyle.none);
            pru.Render(true, false);
            return pru.EndPreview();
        }

        public void Dispose()
        {
            pru.Cleanup();
            if (plantGo) Object.DestroyImmediate(plantGo);
            if (temp) Object.DestroyImmediate(temp);
            if (groundMat) Object.DestroyImmediate(groundMat);
            if (wallMat) Object.DestroyImmediate(wallMat);
        }
    }
}
