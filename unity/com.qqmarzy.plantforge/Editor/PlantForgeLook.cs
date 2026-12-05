// ============================================================================
//  Plant Forge · графика для сцены одной командой. Два пресета:
//  • «Серый демо-стенд» — как демо-сцены движков: тёмный пол с сеткой и
//    крестиками, светлые серые блоки, тёмная туманная «пустота» вокруг,
//    низкое тёплое солнце с длинными мягкими тенями и сильное холодное
//    заполнение, SSAO, нейтральный тонмаппинг, виньетка. Цветные — только растения.
//  • «Яркий уютный день» — тёплое солнце, светлое небо, сочные цвета.
//  Всё — обычными средствами URP, всё можно крутить.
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

        [MenuItem("Tools/Plant Forge/Серый демо-стенд для сцены", priority = 99)]
        static void MenuDemo()
        {
            if (!EditorUtility.DisplayDialog("Plant Forge — серый демо-стенд",
                "Будут настроены:\n• свет, фон-«пустота», туман и камеры в открытой сцене;\n• общий Volume с постобработкой и материалы сетки (Assets/Plant Forge/Look);\n" +
                "• настройки URP проекта: MSAA 4x, цветокоррекция в HDR, тени 4096, SSAO.\n\nМатериалы «Сетка — пол» и «Сетка — блоки» можно сразу класть на свои кубы и пол: сетка считается по миру, клетки одинаковые при любом размере.", "Настроить", "Отмена")) return;
            Debug.Log("Plant Forge: " + ApplyDemo());
        }

        [MenuItem("Tools/Plant Forge/Яркая уютная графика для сцены", priority = 100)]
        static void Menu()
        {
            if (!EditorUtility.DisplayDialog("Plant Forge — графика",
                "Будут настроены:\n• солнце, небо, свет окружения и дымка в открытой сцене;\n• общий Volume с постобработкой (профиль в Assets/Plant Forge/Look);\n" +
                "• настройки URP проекта: MSAA 4x, цветокоррекция в HDR, тени 4096, SSAO.\n\nВсё можно отменить через Ctrl+Z (кроме настроек URP и новых ассетов).", "Настроить", "Отмена")) return;
            Debug.Log("Plant Forge: " + Apply());
        }

        /// <summary>«Яркий уютный день» для проекта и открытой сцены. Возвращает отчёт.</summary>
        public static string Apply()
        {
            var log = new List<string>();
            Pipeline(log, 0.55f, 0.3f, 0.2f);
            var profile = Profile(log);
            Scene(profile, log);
            AssetDatabase.SaveAssets();
            return string.Join("; ", log);
        }

        /// <summary>«Серый демо-стенд» для проекта и открытой сцены. Возвращает отчёт.</summary>
        public static string ApplyDemo()
        {
            var log = new List<string>();
            Pipeline(log, Demo.SsaoIntensity, Demo.SsaoRadius, Demo.SsaoDirect);
            var profile = DemoProfile(log);
            DemoScene(profile, log);
            GridFloor(false); GridFloor(true); GridFloorTerrain(); GridBlock(false); GridBlock(true); GridDark();
            AssetDatabase.SaveAssets();
            return string.Join("; ", log);
        }

        // ---------- URP: сглаживание, цвет, тени, SSAO ----------
        static void Pipeline(List<string> log, float ssaoIntensity, float ssaoRadius, float ssaoDirect)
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
                    Set(fs, "m_Settings.Intensity", ssaoIntensity);
                    Set(fs, "m_Settings.Radius", ssaoRadius);
                    Set(fs, "m_Settings.DirectLightingStrength", ssaoDirect);
                    // гладкое затенение без зерна: 12 выборок, Interleaved Gradient, полное разрешение, размытие с сохранением краёв, вдали гаснет
                    Set(fs, "m_Settings.Samples", 0);          // High — 12 выборок
                    Set(fs, "m_Settings.AOMethod", 1);         // Interleaved Gradient — ровнее синего шума, без «крупы»
                    Set(fs, "m_Settings.BlurQuality", 0);      // High — bilateral
                    Set(fs, "m_Settings.Downsample", false);    // полное разрешение: в половинном шум становится блочным
                    Set(fs, "m_Settings.Falloff", 50f);
                    Set(fs, "m_Settings.Source", 1);               // глубина + нормали: у растений есть проход DepthNormals
                    fs.ApplyModifiedProperties();
                    f.SetActive(true);
                    EditorUtility.SetDirty(f);
                    EditorUtility.SetDirty(rd);
                    ssao = true;
                }
            }
            log.Add(ssao ? $"SSAO {ssaoIntensity:0.##}/{ssaoRadius:0.##} м" : "SSAO не найден: добавьте Screen Space Ambient Occlusion в Renderer, чтобы растения сидели в своих тенях");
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

        // =====================================================================
        //  Серый демо-стенд
        // =====================================================================

        /// <summary>Числа пресета (подобраны по образцу). Цвета — в sRGB, как в инспекторе.</summary>
        public static class Demo
        {
            public static Color Floor = new Color(0.335f, 0.335f, 0.343f);
            public static Color FloorMinor = new Color(0.375f, 0.375f, 0.385f, 1f);
            public static Color FloorMajor = new Color(0.52f, 0.52f, 0.53f, 1f);
            public static Color FloorCross = new Color(0.62f, 0.62f, 0.63f, 1f);
            public static Color Block = new Color(0.56f, 0.56f, 0.57f);
            public static Color BlockMinor = new Color(0.52f, 0.52f, 0.535f, 0.7f);
            public static Color BlockMajor = new Color(0.49f, 0.49f, 0.505f, 0.85f);
            public static Color Dark = new Color(0.14f, 0.14f, 0.15f);
            public static Color SkyTop = new Color(0.32f, 0.32f, 0.345f);
            public static Color Horizon = new Color(0.345f, 0.349f, 0.38f);
            public static Color SkyBottom = new Color(0.31f, 0.31f, 0.33f);
            public static float FogDensity = 0.032f;
            public static Color SunColor = new Color(1f, 0.87f, 0.78f);
            public static float SunIntensity = 1.2f;
            public static Vector3 SunEuler = new Vector3(22f, 110f, 0f);
            public static Color AmbientSky = new Color(0.84f, 0.86f, 0.92f);
            public static Color AmbientEquator = new Color(0.56f, 0.58f, 0.64f);
            public static Color AmbientGround = new Color(0.36f, 0.36f, 0.38f);
            public static float Exposure = 0f;
            public static float Contrast = 0f;
            public static float Saturation = 8f;
            public static float Vignette = 0.3f;
            public static float Bloom = 0.1f;
            public static float SsaoIntensity = 0.8f, SsaoRadius = 0.3f, SsaoDirect = 0.15f;
        }

        static VolumeProfile DemoProfile(List<string> log)
        {
            PlantBaker.EnsureFolder(Folder);
            string path = Folder + "/Серый демо-стенд.asset";
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!p)
            {
                p = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(p, path);
            }
            // нейтральный тонмаппинг: мягко сжимает света и не давит тени в черноту
            Get<Tonemapping>(p).mode.Override(TonemappingMode.Neutral);
            var ca = Get<ColorAdjustments>(p);
            ca.postExposure.Override(Demo.Exposure);
            ca.contrast.Override(Demo.Contrast);
            ca.saturation.Override(Demo.Saturation);
            ca.colorFilter.Override(Color.white);
            var bloom = Get<Bloom>(p);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(Demo.Bloom);
            bloom.scatter.Override(0.6f);
            bloom.tint.Override(Color.white);
            var vig = Get<Vignette>(p);
            vig.color.Override(Color.black);
            vig.center.Override(new Vector2(0.5f, 0.5f));
            vig.intensity.Override(Demo.Vignette);
            vig.smoothness.Override(0.45f);
            vig.rounded.Override(false);
            EditorUtility.SetDirty(p);
            log.Add("профиль «Серый демо-стенд»");
            return p;
        }

        static void DemoScene(VolumeProfile profile, List<string> log)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();
            var vol = FindVolume(roots);
            Undo.RecordObject(vol, "Plant Forge: графика");
            vol.isGlobal = true;
            vol.priority = 10;
            vol.weight = 1;
            vol.sharedProfile = profile;

            var sun = FindSun(roots);
            Undo.RecordObject(sun, "Plant Forge: графика");
            Undo.RecordObject(sun.transform, "Plant Forge: графика");
            sun.useColorTemperature = false;
            sun.color = Demo.SunColor;                     // чуть тёплое солнце, тени — холодные от «неба»
            sun.intensity = Demo.SunIntensity;
            sun.transform.rotation = Quaternion.Euler(Demo.SunEuler);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 1f;
            RenderSettings.sun = sun;

            // фон-«пустота» с горизонтом цвета дымки: пол уходит в фон без шва
            RenderSettings.skybox = BackdropMaterial();
            // сильное мягкое заполнение — тени светлые и чуть голубоватые, как под облачным небом
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Demo.AmbientSky;
            RenderSettings.ambientEquatorColor = Demo.AmbientEquator;
            RenderSettings.ambientGroundColor = Demo.AmbientGround;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;
            // туман: рядом чисто, к 40–60 м всё растворяется в сером
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Demo.Horizon;
            RenderSettings.fogDensity = Demo.FogDensity;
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
                    if (data)
                    {
                        Undo.RecordObject(data, "Plant Forge: графика");
                        data.renderPostProcessing = true;
                        data.renderShadows = true;
                        data.dithering = true;                  // без полос на тёмном градиенте фона
                    }
                    cams++;
                }
            EditorSceneManager.MarkSceneDirty(scene);
            log.Add($"сцена «{scene.name}»: солнце, фон, заполнение, туман, камер {cams}");
        }

        static Volume FindVolume(GameObject[] roots)
        {
            foreach (var r in roots)
                foreach (var v in r.GetComponentsInChildren<Volume>(true))
                    if (v.gameObject.name == VolumeName) return v;
            var go = new GameObject(VolumeName);
            Undo.RegisterCreatedObjectUndo(go, "Plant Forge: графика");
            return go.AddComponent<Volume>();
        }

        static Light FindSun(GameObject[] roots)
        {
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
            return sun;
        }

        static Material BackdropMaterial()
        {
            PlantBaker.EnsureFolder(Folder);
            string path = Folder + "/Фон-пустота.mat";
            var sh = Shader.Find("PlantForge/Backdrop");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            m.SetColor("_TopColor", Demo.SkyTop);
            m.SetColor("_HorizonColor", Demo.Horizon);
            m.SetColor("_BottomColor", Demo.SkyBottom);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Тёмный пол с сеткой: клетки 25 см, толстые линии через метр, крестики через 2 м.
        /// objectSpace — сетка по осям объекта (для наклонённых и повёрнутых, например далёких стен).</summary>
        public static Material GridFloor(bool objectSpace = false) =>
            GridMaterial(objectSpace ? "Сетка — пол (по объекту)" : "Сетка — пол", Demo.Floor, Demo.FloorMinor, Demo.FloorMajor, Demo.FloorCross, 0.32f, objectSpace);

        [MenuItem("Tools/Plant Forge/Материал «Сетка — пол» для Terrain", priority = 101)]
        static void MenuTerrainFloor()
        {
            var m = GridFloorTerrain();
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(m);
            Selection.activeObject = m;
            Debug.Log($"Plant Forge: «{m.name}» — {AssetDatabase.GetAssetPath(m)}. Положите его в Terrain → Settings → Material; дыры рисует кисть Paint Holes.");
        }

        /// <summary>Пол с сеткой для Terrain (шейдер «PlantForge/Grid (Terrain)»): дыры Terrain Holes, «Draw Instanced»,
        /// сетка на склонах с трёх сторон. Цвета и размеры клетки берутся у «Сетка — пол», если он уже есть
        /// (свои настройки пола переносятся), иначе — как у серого демо-стенда.</summary>
        public static Material GridFloorTerrain()
        {
            PlantBaker.EnsureFolder(Folder);
            string path = $"{Folder}/Сетка — пол (Terrain).mat";
            var sh = Shader.Find("PlantForge/Grid (Terrain)");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = !m;
            if (created) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            if (created)
            {
                var floor = AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Сетка — пол.mat");
                if (floor && floor.shader == Shader.Find("PlantForge/Grid"))
                {
                    foreach (var c in new[] { "_BaseColor", "_MinorColor", "_MajorColor", "_CrossColor" }) m.SetColor(c, floor.GetColor(c));
                    foreach (var f in new[] { "_Cell", "_MajorEvery", "_CrossEvery", "_MinorWidth", "_MajorWidth", "_CrossSize", "_CrossWidth", "_Smoothness", "_Specular" })
                        m.SetFloat(f, floor.GetFloat(f));
                }
                else
                {
                    m.SetColor("_BaseColor", Demo.Floor);
                    m.SetColor("_MinorColor", Demo.FloorMinor);
                    m.SetColor("_MajorColor", Demo.FloorMajor);
                    m.SetColor("_CrossColor", Demo.FloorCross);
                    m.SetFloat("_Smoothness", 0.32f);
                }
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Светлые серые блоки с тонкой сеткой. objectSpace — сетка по осям объекта (для наклонённых).</summary>
        public static Material GridBlock(bool objectSpace) =>
            GridMaterial(objectSpace ? "Сетка — блоки (по объекту)" : "Сетка — блоки", Demo.Block, Demo.BlockMinor, Demo.BlockMajor, new Color(1, 1, 1, 0), 0.28f, objectSpace);

        /// <summary>Тёмные детали без сетки (кронштейны, перекладины).</summary>
        public static Material GridDark() =>
            GridMaterial("Тёмные детали", Demo.Dark, Color.clear, Color.clear, Color.clear, 0.3f, false);

        static Material GridMaterial(string name, Color baseColor, Color minor, Color major, Color cross, float smoothness, bool objectSpace)
        {
            PlantBaker.EnsureFolder(Folder);
            string path = $"{Folder}/{name}.mat";
            var sh = Shader.Find("PlantForge/Grid");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            m.SetColor("_BaseColor", baseColor);
            m.SetColor("_MinorColor", minor);
            m.SetColor("_MajorColor", major);
            m.SetColor("_CrossColor", cross);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_ObjectSpace", objectSpace ? 1f : 0f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
