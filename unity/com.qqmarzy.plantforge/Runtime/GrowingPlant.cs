// ============================================================================
//  Plant Forge · растущее растение в сцене
//
//  Вид + зерно → растение; доля роста (0 — семечко, 1 — взрослое) → меш на
//  каждом из четырёх уровней детализации (LODGroup). Пока растение растёт,
//  меши пересобираются шагами (rebuildStep), начиная с того уровня, что сейчас
//  на экране; в игре на всё это есть бюджет времени на кадр (PlantForgeBudget).
// ============================================================================
using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace PlantForge
{
    /// <summary>Сколько миллисекунд за кадр все растения вместе могут тратить на пересборку мешей.</summary>
    public static class PlantForgeBudget
    {
        public static double MillisecondsPerFrame = 3;
        static int frame = -1;
        static double used;
        public static bool CanBuild()
        {
            if (Time.frameCount != frame) { frame = Time.frameCount; used = 0; }
            return used < MillisecondsPerFrame;
        }
        public static void Spend(double ms)
        {
            if (Time.frameCount != frame) { frame = Time.frameCount; used = 0; }
            used += ms;
        }
    }

    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Plant Forge/Растение")]
    public sealed class GrowingPlant : MonoBehaviour
    {
        public enum SupportMode { None, Wall }

        [Tooltip("Вид растения (ассет Plant Forge)")] public PlantSpecies species;
        [Tooltip("Зерно: разные зёрна — разные растения одного вида")] public int seed = 1;
        [Range(0, 1), Tooltip("Доля полного роста: 0 — семечко, 1 — взрослое растение")] public float growth = 1f;
        [Tooltip("Расти само во время игры")] public bool growInPlayMode;
        [Tooltip("Сколько дней роста проходит за секунду игры")] public float daysPerSecond = 1f;
        [Range(0.25f, 3f), Tooltip("Множитель детализации всех уровней")] public float detail = 1f;
        [Tooltip("Опора: стена позади растения (по оси −Z). Лазающие растения ползут по ней")] public SupportMode support = SupportMode.None;
        [Tooltip("Расстояние от растения до стены, м")] public float wallDistance = 0.18f;
        [Tooltip("Искать стену лучом назад (−Z) при включении")] public bool findWall = true;
        public LayerMask wallMask = ~0;
        [Tooltip("Материал растения (шейдер PlantForge/Plant). Пусто — общий по умолчанию")] public Material material;
        [Tooltip("Материал плодов (шейдер PlantForge/PlantImpostor). Пусто — общий по умолчанию")] public Material impostorMaterial;
        public ShadowCastingMode shadows = ShadowCastingMode.On;
        [Range(0.002f, 0.1f), Tooltip("Пересобирать, когда рост изменился хотя бы на эту долю")] public float rebuildStep = 0.01f;

        public PlantInstance Instance => inst;
        public double Days => inst?.days ?? 0;
        public double AgeDays
        {
            get => growth * Days;
            set => growth = Days > 0 ? Mathf.Clamp01((float)(value / Days)) : 1f;
        }
        public int Organs => inst?.organs ?? 0;
        public int Triangles(int lod) => tris[Mathf.Clamp(lod, 0, 3)];
        public float Size => (float)size;
        public Mesh GetMesh(int lod) => meshes[Mathf.Clamp(lod, 0, 3)];
        public LODGroup LodGroup => lodGroup;
        public bool HasDirtyLods { get { for (int i = 0; i < 4; i++) if (dirty[i]) return true; return false; } }
        public event Action Rebuilt;
        /// <summary>Какой уровень пересобирать первым (−1 — тот, что сейчас виден камере сцены или главной камере).</summary>
        [NonSerialized] public int preferredLod = -1;

        PlantInstance inst;
        int instSeed = int.MinValue, instVersion = int.MinValue;
        PlantSpecies instSpecies;
        readonly Mesh[] meshes = new Mesh[4];
        readonly MeshRenderer[] renderers = new MeshRenderer[4];
        readonly double[] builtAge = { double.NaN, double.NaN, double.NaN, double.NaN };
        readonly int[] tris = new int[4];
        readonly bool[] dirty = { true, true, true, true };
        double size = 1, sizeAge = double.NaN;
        Vector3 center;
        LODGroup lodGroup;
        string envKey = "";
        static MeshBuilder shared;
        static Material defMat, defImpMat;
        static MaterialPropertyBlock mpb;
        static readonly int SelId = Shader.PropertyToID("_PFSel"), SelAmtId = Shader.PropertyToID("_PFSelAmt");

        // ---------- жизненный цикл ----------
        void OnEnable()
        {
            Setup();
            if (findWall && support == SupportMode.Wall) FindWall();
            MarkDirty();
            Refresh(!Application.isPlaying);
        }
        void OnDestroy()
        {
            for (int i = 0; i < 4; i++) if (meshes[i]) DestroyObj(meshes[i]);
            var kids = new GameObject[4];
            for (int i = 0; i < 4; i++) kids[i] = renderers[i] ? renderers[i].gameObject : null;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                // компонент сняли, а объект остался — убрать дочерние LOD (если объект удаляется целиком, они уйдут вместе с ним)
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    foreach (var k in kids)
                        if (k && k.transform.parent && !k.transform.parent.GetComponent<GrowingPlant>()) DestroyImmediate(k);
                };
                return;
            }
#endif
            foreach (var k in kids) if (k) Destroy(k);
        }
        void Update()
        {
            if (Application.isPlaying && growInPlayMode && growth < 1f && Days > 0)
                growth = Mathf.Min(1f, growth + (float)(daysPerSecond * Time.deltaTime / Days));
            Refresh(false);
#if UNITY_EDITOR
            // в редакторе Update приходит только при изменениях сцены — дособрать остальные уровни следующими тактами
            if (!Application.isPlaying && HasDirtyLods) UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
        }
#if UNITY_EDITOR
        void OnValidate()
        {
            MarkDirty();
            UnityEditor.EditorApplication.delayCall += () => { if (this) { Setup(); Refresh(true); } };
        }
#endif
        static void DestroyObj(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ---------- подготовка: LODGroup и четыре дочерних объекта ----------
        void Setup()
        {
            lodGroup = GetComponent<LODGroup>();
            if (!lodGroup) lodGroup = gameObject.AddComponent<LODGroup>();
            var mats = new[] { Mat(false), Mat(true) };
            for (int i = 0; i < 4; i++)
            {
                string nm = "LOD" + i;
                Transform t = transform.Find(nm);
                if (!t)
                {
                    var go = new GameObject(nm);
                    t = go.transform;
                    t.SetParent(transform, false);
                }
                t.gameObject.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;
                t.gameObject.layer = gameObject.layer;
                var mf = t.GetComponent<MeshFilter>(); if (!mf) mf = t.gameObject.AddComponent<MeshFilter>();
                var mr = t.GetComponent<MeshRenderer>(); if (!mr) mr = t.gameObject.AddComponent<MeshRenderer>();
                if (!meshes[i])
                {
                    var old = mf.sharedMesh;
                    if (old && (old.hideFlags & HideFlags.DontSave) != 0 && old.name.StartsWith("Plant Forge")) meshes[i] = old;
                    else { meshes[i] = new Mesh { name = "Plant Forge LOD" + i, hideFlags = HideFlags.DontSave }; meshes[i].MarkDynamic(); }
                }
                mf.sharedMesh = meshes[i];
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = shadows;
                mr.receiveShadows = true;
                mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                renderers[i] = mr;
            }
            var lods = new LOD[4];
            for (int i = 0; i < 4; i++)
                lods[i] = new LOD(i < 3 ? (float)Builder.LODS[i].screen : 0.004f, new Renderer[] { renderers[i] });
            lodGroup.SetLODs(lods);
            lodGroup.fadeMode = LODFadeMode.CrossFade;
            lodGroup.animateCrossFading = true;
        }

        Material Mat(bool imp)
        {
            if (imp ? impostorMaterial : material) return imp ? impostorMaterial : material;
            return DefaultMaterial(imp);
        }
        /// <summary>Общий материал по умолчанию (шейдеры лежат в Resources, поэтому попадают в сборку).</summary>
        public static Material DefaultMaterial(bool impostor)
        {
            if (impostor ? defImpMat : defMat) return impostor ? defImpMat : defMat;
            var sh = Resources.Load<Shader>(impostor ? "PlantForge/PlantForgeImpostor" : "PlantForge/PlantForge");
            if (!sh) sh = Shader.Find(impostor ? "PlantForge/PlantImpostor" : "PlantForge/Plant");
            if (!sh) { Debug.LogError("Plant Forge: не найден шейдер растения"); return null; }
            var m = new Material(sh) { name = impostor ? "Plant Forge Impostor (default)" : "Plant Forge (default)", hideFlags = HideFlags.DontSave };
            if (impostor) defImpMat = m; else defMat = m;
            return m;
        }

        // ---------- опора ----------
        public PlantEnv CurrentEnv() => support == SupportMode.Wall ? PlantEnv.Wall(-Mathf.Max(0.003f, wallDistance)) : null;
        /// <summary>Найти стену лучом назад (по −Z растения). true — нашли, опора включена.</summary>
        public bool FindWall()
        {
            Vector3 origin = transform.position + transform.up * 0.3f;
            if (Physics.Raycast(origin, -transform.forward, out var hit, 3f, wallMask, QueryTriggerInteraction.Ignore))
            {
                wallDistance = hit.distance / Mathf.Max(1e-3f, Mathf.Abs(transform.lossyScale.z));
                support = SupportMode.Wall;
                MarkDirty();
                return true;
            }
            return false;
        }

        // ---------- пересборка ----------
        public void MarkDirty() { for (int i = 0; i < 4; i++) dirty[i] = true; sizeAge = double.NaN; }

        bool SyncInstance()
        {
            if (!species) { inst = null; instSpecies = null; return false; }
            if (inst != null && instSpecies == species && instSeed == seed && instVersion == species.Version) return true;
            try { inst = Compiler.Compile(species.Species, seed); }
            catch (Exception e) { Debug.LogException(e, this); inst = null; return false; }
            instSpecies = species; instSeed = seed; instVersion = species.Version;
            MarkDirty();
            return true;
        }

        /// <summary>Привести меши к текущему росту. all = true — все уровни сразу, без бюджета.</summary>
        public void Refresh(bool all)
        {
            if (!lodGroup) Setup();
            if (!SyncInstance()) { for (int i = 0; i < 4; i++) if (meshes[i]) meshes[i].Clear(); return; }
            var env = CurrentEnv();
            string ek = env == null ? "" : env.wallZ.ToString("R");
            if (ek != envKey) { envKey = ek; MarkDirty(); }
            double age = AgeDays, step = Math.Max(1e-6, rebuildStep * Days);
            if (double.IsNaN(sizeAge) || Math.Abs(age - sizeAge) >= step)
            {
                var b = Builder.MeasurePlant(inst, age, env);
                size = Builder.PlantSize(b);
                sizeAge = age;
                if (b.Valid) center = new Vector3((float)(b.min.x + b.max.x) * 0.5f, (float)(b.min.y + b.max.y) * 0.5f, (float)(b.min.z + b.max.z) * 0.5f);
                lodGroup.localReferencePoint = center;
                lodGroup.size = (float)size;
            }
            int cur = preferredLod >= 0 ? Mathf.Clamp(preferredLod, 0, 3) : CurrentLod();
            for (int n = 0; n < 4; n++)
            {
                int lod = (cur + n) % 4;
                if (!(dirty[lod] || double.IsNaN(builtAge[lod]) || Math.Abs(age - builtAge[lod]) >= step)) continue;
                // видимый уровень, которого ещё нет вовсе, собираем сразу: растение не должно пропадать на старте
                bool mustHave = n == 0 && double.IsNaN(builtAge[lod]);
                if (!all && Application.isPlaying && !mustHave && !PlantForgeBudget.CanBuild()) break;
                BuildLod(lod, age, env);
                if (!all && !Application.isPlaying) break;            // в редакторе — по уровню за вызов, остальное догонит следующий
            }
        }
        /// <summary>Собрать следующий устаревший уровень (для плавной работы конструктора). false — всё собрано.</summary>
        public bool BuildNextDirty()
        {
            if (!SyncInstance()) return false;
            for (int n = 0; n < 4; n++) if (dirty[n] || double.IsNaN(builtAge[n])) { BuildLod(n, AgeDays, CurrentEnv()); return true; }
            return false;
        }

        void BuildLod(int lod, double age, PlantEnv env)
        {
            var sw = Stopwatch.StartNew();
            var B = shared ??= new MeshBuilder();
            Builder.BuildMesh(inst, age, lod, size, detail, env, B);
            if (!meshes[lod]) Setup();
            PlantMesh.Apply(B, meshes[lod]);
            tris[lod] = B.Tris;
            builtAge[lod] = age;
            dirty[lod] = false;
            if (Application.isPlaying) PlantForgeBudget.Spend(sw.Elapsed.TotalMilliseconds);
            Rebuilt?.Invoke();
        }

        /// <summary>Отдельная копия меша уровня lod в текущем возрасте (для запекания).</summary>
        public Mesh BakeLod(int lod)
        {
            if (!SyncInstance()) return null;
            var B = new MeshBuilder();
            Builder.BuildMesh(inst, AgeDays, lod, size, detail, CurrentEnv(), B);
            var m = new Mesh { name = (species ? species.name : "Plant") + " LOD" + lod };
            PlantMesh.Apply(B, m);
            return m;
        }

        /// <summary>Какой уровень сейчас на экране у главной камеры (в редакторе — у камеры сцены).</summary>
        public int CurrentLod()
        {
            Camera cam = Camera.main;
#if UNITY_EDITOR
            if (!Application.isPlaying && UnityEditor.SceneView.lastActiveSceneView) cam = UnityEditor.SceneView.lastActiveSceneView.camera;
#endif
            return cam ? LodForCamera(cam) : 0;
        }

        /// <summary>Доля высоты экрана, которую растение занимает у камеры (как считает LODGroup).</summary>
        public float ScreenHeight(Camera cam)
        {
            float sc = Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z));
            float s = (float)size * sc;
            if (cam.orthographic) return s / (2f * Mathf.Max(1e-4f, cam.orthographicSize)) * QualitySettings.lodBias;
            float d = Vector3.Distance(cam.transform.position, transform.TransformPoint(center));
            return s / (2f * Mathf.Max(1e-3f, d) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
        }

        /// <summary>Какой уровень детализации покажет эта камера.</summary>
        public int LodForCamera(Camera cam)
        {
            float h = ScreenHeight(cam);
            for (int i = 0; i < 3; i++) if (h >= Builder.LODS[i].screen) return i;
            return 3;
        }

        /// <summary>Подсветить часть вида (номер из PlantInstance.partIndex), amount 0 — выключить.</summary>
        public void SetHighlight(int part, float amount)
        {
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(SelId, part);
                mpb.SetFloat(SelAmtId, amount);
                r.SetPropertyBlock(mpb);
            }
        }
    }
}
