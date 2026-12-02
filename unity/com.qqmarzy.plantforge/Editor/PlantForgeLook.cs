// ============================================================================
//  Plant Forge · «яркая уютная» графика для сцены одной командой:
//  тёплое солнце с мягкими тенями, светлое небо, мягкий свет из окружения,
//  лёгкая дымка вдали, цветокоррекция (тепло, сочность, мягкие тени без
//  черноты), лёгкое свечение и виньетка, сглаживание MSAA для краёв листьев,
//  мягкое затенение SSAO. Всё — обычными средствами URP, всё можно крутить.
// ============================================================================
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PlantForge.Editor
{
    public static class PlantForgeLook
    {
        public const string Folder = "Assets/Plant Forge/Look";
        const string VolumeName = "Свет и цвет (Plant Forge)";

        [MenuItem("Tools/Plant Forge/Яркая уютная графика для сцены", priority = 100)]
        static void Menu()
        {
            if (!EditorUtility.DisplayDialog("Plant Forge — графика",
                "Будут настроены:\n• солнце, небо, свет окружения и дымка в открытой сцене;\n• общий Volume с постобработкой (профиль в Assets/Plant Forge/Look);\n" +
                "• настройки URP проекта: MSAA 4x, цветокоррекция в HDR, тени 4096, SSAO.\n\nВсё можно отменить через Ctrl+Z (кроме настроек URP и новых ассетов).", "Настроить", "Отмена")) return;
            Debug.Log("Plant Forge: " + Apply());
        }

        /// <summary>Настроить проект и открытую сцену. Возвращает отчёт.</summary>
        public static string Apply()
        {
            var log = new List<string>();
            Pipeline(log);
            var profile = Profile(log);
            Scene(profile, log);
            AssetDatabase.SaveAssets();
            return string.Join("; ", log);
        }

        // ---------- URP: сглаживание, цвет, тени, SSAO ----------
        static void Pipeline(List<string> log)
        {
            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (!rp) { log.Add("URP не активен — настройки конвейера пропущены"); return; }
            var so = new SerializedObject(rp);
            Set(so, "m_MSAA", 4);                         // края листьев — alpha to coverage, ему нужен MSAA
            Set(so, "m_SupportsHDR", true);
            Set(so, "m_ColorGradingMode", 1);             // цветокоррекция в HDR
            Set(so, "m_ColorGradingLutSize", 32);
            Set(so, "m_MainLightShadowsSupported", true);
            Set(so, "m_MainLightShadowmapResolution", 4096);
            Set(so, "m_SoftShadowsSupported", true);
            Set(so, "m_SoftShadowQuality", 3);
            Set(so, "m_ShadowDistance", 60f);
            Set(so, "m_ShadowCascadeCount", 4);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(rp);
            log.Add($"URP «{rp.name}»: MSAA 4x, HDR, тени 4096 / 60 м");

            var list = so.FindProperty("m_RendererDataList");
            bool ssao = false;
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                if (!(list.GetArrayElementAtIndex(i).objectReferenceValue is ScriptableRendererData rd)) continue;
                foreach (var f in rd.rendererFeatures)
                {
                    if (!f || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                    var fs = new SerializedObject(f);
                    Set(fs, "m_Settings.Intensity", 0.55f);
                    Set(fs, "m_Settings.Radius", 0.35f);
                    Set(fs, "m_Settings.DirectLightingStrength", 0.2f);
                    Set(fs, "m_Settings.Source", 1);               // глубина + нормали: у растений есть проход DepthNormals
                    fs.ApplyModifiedProperties();
                    f.SetActive(true);
                    EditorUtility.SetDirty(f);
                    EditorUtility.SetDirty(rd);
                    ssao = true;
                }
            }
            log.Add(ssao ? "SSAO мягче" : "SSAO не найден: добавьте Screen Space Ambient Occlusion в Renderer, чтобы растения сидели в своих тенях");
        }

        static void Set(SerializedObject so, string path, object v)
        {
            var p = so.FindProperty(path);
            if (p == null) return;
            switch (p.propertyType)
            {
                case SerializedPropertyType.Boolean: p.boolValue = (bool)v; break;
                case SerializedPropertyType.Float: p.floatValue = System.Convert.ToSingle(v); break;
                case SerializedPropertyType.Integer: p.intValue = System.Convert.ToInt32(v); break;
                case SerializedPropertyType.Enum: p.intValue = System.Convert.ToInt32(v); break;
            }
        }

        // ---------- постобработка ----------
        static VolumeProfile Profile(List<string> log)
        {
            PlantBaker.EnsureFolder(Folder);
            string path = Folder + "/Яркий уютный день.asset";
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!p)
            {
                p = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(p, path);
            }
            // мягкий тонмаппинг без «киношной» серости: цвета остаются сочными
            Get<Tonemapping>(p).mode.Override(TonemappingMode.Neutral);
            var ca = Get<ColorAdjustments>(p);
            ca.postExposure.Override(0.12f);
            ca.contrast.Override(10f);
            ca.saturation.Override(18f);
            ca.colorFilter.Override(new Color(1f, 0.99f, 0.975f));
            var wb = Get<WhiteBalance>(p);
            wb.temperature.Override(4f);                   // чуть теплее
            wb.tint.Override(1f);
            // тени чуть сиреневые и не чёрные, светлые места — тёплые
            var smh = Get<ShadowsMidtonesHighlights>(p);
            smh.shadows.Override(new Vector4(0.94f, 0.97f, 1.12f, 0.0f));
            smh.highlights.Override(new Vector4(1.04f, 1.02f, 0.97f, 0f));
            var lgg = Get<LiftGammaGain>(p);
            lgg.lift.Override(new Vector4(1f, 0.99f, 1.01f, 0.025f));
            var bloom = Get<Bloom>(p);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.65f);
            bloom.tint.Override(new Color(1f, 0.93f, 0.82f));
            var vig = Get<Vignette>(p);
            vig.color.Override(new Color(0.2f, 0.13f, 0.08f));
            vig.intensity.Override(0.2f);
            vig.smoothness.Override(0.5f);
            vig.rounded.Override(false);
            EditorUtility.SetDirty(p);
            log.Add("профиль «Яркий уютный день»");
            return p;
        }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (!p.TryGet<T>(out var c))
            {
                c = p.Add<T>(false);
                c.name = typeof(T).Name;
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, p);
            }
            c.active = true;
            return c;
        }

        // ---------- сцена: солнце, небо, окружение, дымка, камера ----------
        static void Scene(VolumeProfile profile, List<string> log)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();

            Volume vol = null;
            foreach (var r in roots)
                foreach (var v in r.GetComponentsInChildren<Volume>(true))
                    if (v.gameObject.name == VolumeName) vol = v;
            if (!vol)
            {
                var go = new GameObject(VolumeName);
                Undo.RegisterCreatedObjectUndo(go, "Plant Forge: графика");
                vol = go.AddComponent<Volume>();
            }
            Undo.RecordObject(vol, "Plant Forge: графика");
            vol.isGlobal = true;
            vol.priority = 10;                              // поверх общих Volume сцены
            vol.weight = 1;
            vol.sharedProfile = profile;

            Light sun = RenderSettings.sun;
            if (!sun)
                foreach (var r in roots)
                    foreach (var l in r.GetComponentsInChildren<Light>(true))
                        if (!sun && l.type == LightType.Directional) sun = l;
            if (!sun)
            {
                var go = new GameObject("Солнце");
                Undo.RegisterCreatedObjectUndo(go, "Plant Forge: графика");
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            Undo.RecordObject(sun, "Plant Forge: графика");
            Undo.RecordObject(sun.transform, "Plant Forge: графика");
            sun.useColorTemperature = false;
            sun.color = new Color(1f, 0.94f, 0.84f);       // тёплое послеполуденное солнце
            sun.intensity = 1.8f;
            sun.transform.rotation = Quaternion.Euler(38f, 145f, 0f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.88f;                     // тень есть, но не провал
            RenderSettings.sun = sun;

            var sky = SkyMaterial();
            RenderSettings.skybox = sky;
            // свет окружения: голубое небо сверху, тёплый отражённый от земли снизу
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.7f, 0.88f);
            RenderSettings.ambientEquatorColor = new Color(0.74f, 0.74f, 0.7f);
            RenderSettings.ambientGroundColor = new Color(0.46f, 0.39f, 0.31f);
            // лёгкая дымка вдали: даль светлее и голубее, ближний план сочный
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.78f, 0.84f, 0.89f);
            RenderSettings.fogStartDistance = 35f;
            RenderSettings.fogEndDistance = 260f;
            DynamicGI.UpdateEnvironment();

            int cams = 0;
            foreach (var r in roots)
                foreach (var cam in r.GetComponentsInChildren<Camera>(true))
                {
                    Undo.RecordObject(cam, "Plant Forge: графика");
                    cam.clearFlags = CameraClearFlags.Skybox;
                    cam.allowHDR = true;
                    cam.allowMSAA = true;
                    var data = cam.GetUniversalAdditionalCameraData();
                    if (data) { Undo.RecordObject(data, "Plant Forge: графика"); data.renderPostProcessing = true; data.renderShadows = true; }
                    cams++;
                }
            EditorSceneManager.MarkSceneDirty(scene);
            log.Add($"сцена «{scene.name}»: солнце, небо, окружение, дымка, камер {cams}");
        }

        static Material SkyMaterial()
        {
            string path = Folder + "/Небо.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetFloat("_SunDisk", 2);
            m.SetFloat("_SunSize", 0.035f);
            m.SetFloat("_SunSizeConvergence", 6f);
            m.SetFloat("_AtmosphereThickness", 0.78f);    // чище и голубее
            m.SetColor("_SkyTint", new Color(0.52f, 0.57f, 0.64f));
            m.SetColor("_GroundColor", new Color(0.56f, 0.5f, 0.42f));
            m.SetFloat("_Exposure", 1.3f);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
