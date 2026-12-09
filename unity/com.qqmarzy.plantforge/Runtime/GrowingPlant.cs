// ============================================================================
//  Plant Forge · растущее растение в сцене
//
//  Вид + зерно → растение; доля роста (0 — семечко, 1 — взрослое) → меш на
//  каждом из четырёх уровней детализации (LODGroup).
//
//  В игре растение по умолчанию вырастает само из семечка. Рост плавный:
//  видимый уровень пересобирается часто (общая очередь на все растения
//  с бюджетом времени на кадр, первыми — самые заметные), причём меш
//  хранит две формы одной сетки — «сейчас» и чуть «на вырост», — и шейдер
//  каждый кадр ведёт каждую вершину от первой ко второй. Следующая пара
//  собирается заранее и начинается ровно с той формы, к которой пришла
//  предыдущая («ключевые кадры»), — каждый лист, стебель и цветок движется
//  непрерывно, без рывков на пересборках.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace PlantForge
{
    /// <summary>Общая очередь пересборок в игре: за кадр — не дольше MillisecondsPerFrame, самые заметные растения — первыми.</summary>
    public static class PlantForgeBudget
    {
        /// <summary>Сколько миллисекунд за кадр все растения вместе могут тратить на пересборку мешей.</summary>
        public static double MillisecondsPerFrame = 3;

        struct Req { public GrowingPlant p; public int job; public float pri; }
        sealed class ByPriority : IComparer<Req> { public int Compare(Req a, Req b) => b.pri.CompareTo(a.pri); }
        static readonly List<Req> reqs = new List<Req>(256);
        static readonly ByPriority order = new ByPriority();
        static readonly Stopwatch watch = new Stopwatch();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => reqs.Clear();

        internal static void Request(GrowingPlant p, int job, float priority)
        {
            PlantForgeRunner.Ensure();
            reqs.Add(new Req { p = p, job = job, pri = priority });
        }

        internal static void Process()
        {
            if (reqs.Count == 0) return;
            reqs.Sort(order);
            watch.Restart();
            int built = 0;
            for (int i = 0; i < reqs.Count; i++)
            {
                if (built > 0 && watch.Elapsed.TotalMilliseconds >= MillisecondsPerFrame) break;
                var r = reqs[i];
                if (r.p && r.p.RunJob(r.job)) built++;
            }
            reqs.Clear();
        }
    }

    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Plant Forge/Растение")]
    public sealed class GrowingPlant : MonoBehaviour
    {
        public enum SupportMode { None, Wall }

        [Tooltip("Вид растения (ассет Plant Forge)")] public PlantSpecies species;
        [Tooltip("Зерно: разные зёрна — разные растения одного вида")] public int seed = 1;
        [Range(0, 1), Tooltip("Доля полного роста: 0 — семечко, 1 — взрослое. В редакторе — что показать, в игре — сколько выросло сейчас")] public float growth = 1f;
        [Tooltip("Режим роста (свойство Mode): true — Auto, растёт само от «Начать с» до взрослого; false — External, возраст задаёт игровой код")] public bool growOnPlay = true;
        [Range(0, 1), Tooltip("С какой доли роста начинать в игре: 0 — из семечка")] public float startGrowth = 0f;
        [Tooltip("Сколько дней роста проходит за секунду игры")] public float daysPerSecond = 1f;
        [Range(0.25f, 3f), Tooltip("Множитель детализации всех уровней")] public float detail = 1f;
        [Tooltip("Опора: стена позади растения (по оси −Z). Лазающие растения ползут по ней")] public SupportMode support = SupportMode.None;
        [Tooltip("Расстояние от растения до стены, м")] public float wallDistance = 0.18f;
        [Tooltip("Искать стену лучом назад (−Z) при включении")] public bool findWall = true;
        public LayerMask wallMask = ~0;
        [Tooltip("Материал растения (шейдер PlantForge/Plant). Пусто — общий по умолчанию")] public Material material;
        [Tooltip("Материал плодов (шейдер PlantForge/PlantImpostor). Пусто — общий по умолчанию")] public Material impostorMaterial;
        public ShadowCastingMode shadows = ShadowCastingMode.On;
        [Range(0.001f, 0.05f), Tooltip("Как часто пересобирать видимый уровень, пока растение растёт (доля роста). Между пересборками форма плавно перетекает в следующую")] public float rebuildStep = 0.012f;

        public PlantInstance Instance => inst;
        public double Days => inst?.days ?? 0;
        /// <summary>Возраст в днях роста: Growth × GrowthDuration. Задаёт — то же, что SetAge(value).</summary>
        public double AgeDays
        {
            get => growth * GrowthDuration;
            set => SetAge(value);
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
        readonly MeshFilter[] filters = new MeshFilter[4];
        // следующий ключевой кадр, собранный заранее: меш spare с формами pendA → pendB, ставится в момент age = pendA
        readonly Mesh[] spare = new Mesh[4];
        readonly double[] pendA = { double.NaN, double.NaN, double.NaN, double.NaN }, pendB = { double.NaN, double.NaN, double.NaN, double.NaN };
        readonly bool[] pendMorph = new bool[4];
        readonly Vector3[] pendExtA = new Vector3[4], pendExtB = new Vector3[4];
        readonly int[] pendTris = new int[4];
        readonly double[] builtAge = { double.NaN, double.NaN, double.NaN, double.NaN };
        readonly int[] tris = new int[4];
        readonly bool[] dirty = { true, true, true, true };
        // плавный рост: меш уровня собран на возраст builtAge (пока растёт — чуть впереди текущего);
        // видимый размер идёт по прямой от того, что было видно при сборке (dispAge, dispExt), к размеру меша (meshExt)
        readonly Vector3[] meshExt = new Vector3[4], dispExt = new Vector3[4];
        readonly double[] dispAge = { double.NaN, double.NaN, double.NaN, double.NaN };
        // плавный рост по вершинам: меш уровня хранит форму «сейчас» (возраст morphA) и «на вырост» (builtAge);
        // NaN — обычный меш (тогда — запасной путь: растяжение дочернего объекта)
        readonly double[] morphA = { double.NaN, double.NaN, double.NaN, double.NaN };
        readonly Vector3[] morphExt = new Vector3[4];
        readonly float[] morphShown = { -1, -1, -1, -1 };
        int growDir;    // куда шёл рост в последнем такте: 1 — растёт, −1 — назад, 0 — стоит
        int moveDir; float movedAt = float.NegativeInfinity;
        /// <summary>Сколько секунд возраст должен простоять, чтобы растение считалось остановившимся и меш довёлся точно
        /// (без второй формы). Внешний код, меняющий возраст чаще, не вызывает точной пересборки на каждый шаг.</summary>
        const float SettleSeconds = 0.5f;
        float leadScale = 1;   // мелкое на экране растение пересобирается реже (шаг до 6 раз больше) — плавность та же
        int lastCur = -1;      // какой уровень был на экране в прошлом такте
        readonly int[] waitSince = { -1, -1, -1, -1, -1 };   // с какого кадра уровень (и замер размера — [4]) ждёт очереди
        bool playStarted, cleared;
        double size = 1, sizeAge = double.NaN, lastAge = double.NaN;
        // публичный API: пауза роста, события
        bool growthPaused, initRaised, geometryAwaited, lastFull;

        Vector3 center;
        LODGroup lodGroup;
        double envZ = double.NaN;   // NaN — без опоры
        PlantEnv envCache;
        const int MeasureJob = 4;   // в очереди: пересчитать размер растения
        const int MaxWaitFrames = 15;
        static bool interpolate = true;   // для сравнения в отладке: false — только пересборки
        static bool morphing = true;      // для сравнения в отладке: false — старый способ (растяжение уровня)
        static MeshBuilder shared, sharedA;
        static BuildPlan plan;
        static int morphBuilt, morphFailed;
        /// <summary>Сколько раз пара форм для плавного роста собралась и сколько раз сетки не совпали (для проверки).</summary>
        public static (int ok, int failed) MorphStats => (morphBuilt, morphFailed);
        static readonly int MorphId = Shader.PropertyToID("_PFMorph");
        static Material defMat, defImpMat;
        static MaterialPropertyBlock mpb;
        static readonly int SelId = Shader.PropertyToID("_PFSel"), SelAmtId = Shader.PropertyToID("_PFSelAmt");

        // =====================================================================
        //  Публичный API для игрового кода (README пакета, раздел «Управление из кода»)
        //  Единица возраста — день роста (так заданы сроки в виде). Источник истины — Growth (0…1):
        //  AgeDays = Growth × GrowthDuration, поэтому возраст и доля роста не расходятся.
        //  Установка возраста только запоминает его: меш догоняет через обычную очередь пересборки
        //  с плавным ростом; immediate = true — видимый уровень собирается сразу и точно (восстановление, перезапуск).
        // =====================================================================

        /// <summary>Готово первое изображение: вид собран, видимый уровень построен на текущий возраст. Приходит
        /// в Update (не внутри Create), поэтому на него успевает подписаться код, создавший растение.</summary>
        public event Action<GrowingPlant> Initialized;
        /// <summary>Изменилось процедурное состояние через API: возраст (SetAge, SetGrowth, AdvanceAge),
        /// ApplyState. Повторная установка того же значения события не даёт. Сам рост в режиме Auto события
        /// не даёт (он идёт каждый кадр) — следите за FullyGrown или читайте Growth.</summary>
        public event Action<GrowingPlant> StateChanged;
        /// <summary>Рост дошёл до 1 (в режиме Auto, через API или восстановлением). Растение, созданное или
        /// включённое уже взрослым, этого события не даёт — только Initialized.</summary>
        public event Action<GrowingPlant> FullyGrown;
        /// <summary>Видимая форма снова соответствует состоянию после изменения, которому понадобилась пересборка
        /// (скачок возраста, восстановление, перезапуск роста). Мелкий шаг внутри плавного перехода пересборки
        /// не требует — события нет, IsGeometryCurrent и так true. При immediate приходит сразу, внутри вызова.</summary>
        public event Action<GrowingPlant> GeometryReady;

        /// <summary>Создать растение: вид, зерно, начальная доля роста, режим роста, место. Компоненты, уровни
        /// детализации и материалы настраиваются сами. Видимый уровень строится сразу.</summary>
        public static GrowingPlant Create(PlantSpecies species, int seed, float growth, GrowthMode mode,
            Vector3 position, Quaternion rotation, Transform parent = null)
        {
            if (!species) throw new ArgumentNullException(nameof(species));
            var go = NewPlantObject(species.name, position, rotation, parent);
            var p = go.AddComponent<GrowingPlant>();
            p.species = species;
            p.seed = seed;
            p.growth = Clamp01(growth);
            p.startGrowth = p.growth;
            p.Mode = mode;
            p.playStarted = true;          // не сбрасывать рост к «Начать с» при появлении
            go.SetActive(true);
            return p;
        }

        /// <summary>Создать растение в возрасте ageDays (дни роста; больше длительности — взрослое).
        /// То же, что Create с долей роста, но без пересчёта на стороне игры.</summary>
        public static GrowingPlant CreateAtAge(PlantSpecies species, int seed, double ageDays, GrowthMode mode,
            Vector3 position, Quaternion rotation, Transform parent = null)
        {
            if (!species) throw new ArgumentNullException(nameof(species));
            var go = NewPlantObject(species.name, position, rotation, parent);
            var p = go.AddComponent<GrowingPlant>();
            p.species = species;
            p.seed = seed;
            double d = p.GrowthDuration;   // вид собирается здесь: длительность нужна для перевода дней в долю
            p.growth = d > 0 ? Clamp01((float)(ageDays / d)) : 1f;
            p.startGrowth = p.growth;
            p.Mode = mode;
            p.playStarted = true;
            go.SetActive(true);
            return p;
        }

        /// <summary>Создать растение из сохранённого состояния. species — вид, если в состоянии нет ссылки
        /// на ассет (например, состояние прочитано из JSON).</summary>
        public static GrowingPlant Create(in PlantState state, Vector3 position, Quaternion rotation,
            Transform parent = null, PlantSpecies species = null)
        {
            var sp = species ? species : state.species;
            if (!sp) throw new ArgumentException("Plant Forge: в состоянии нет вида — передайте species", nameof(species));
            var go = NewPlantObject(sp.name, position, rotation, parent);
            var p = go.AddComponent<GrowingPlant>();
            p.SetFields(state, sp);
            go.SetActive(true);
            return p;
        }

        static GameObject NewPlantObject(string name, Vector3 position, Quaternion rotation, Transform parent)
        {
            var go = new GameObject(name);
            go.SetActive(false);           // настроить до Awake/OnEnable
            if (parent) go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            return go;
        }

        /// <summary>Кто меняет возраст в игре: Auto — растёт само (daysPerSecond), External — только внешний код.
        /// Хранится в поле growOnPlay (Auto = true), так что старые сцены работают как раньше.</summary>
        public GrowthMode Mode
        {
            get => growOnPlay ? GrowthMode.Auto : GrowthMode.External;
            set => growOnPlay = value == GrowthMode.Auto;
        }
        /// <summary>Рост в режиме Auto приостановлен.</summary>
        public bool IsGrowthPaused => growthPaused;
        /// <summary>Приостановить самостоятельный рост (режим Auto). На внешнее управление не влияет.</summary>
        public void PauseGrowth() => growthPaused = true;
        /// <summary>Продолжить самостоятельный рост (режим Auto).</summary>
        public void ResumeGrowth() => growthPaused = false;

        /// <summary>Доля основного периода роста, 0…1 (источник истины для возраста). Задаёт — то же, что SetGrowth.</summary>
        public float Growth { get => growth; set => SetGrowth(value); }
        /// <summary>Длительность основного периода роста, дни роста (0 — вид не задан или не собрался).</summary>
        public double GrowthDuration => SyncInstance() ? Days : 0;
        /// <summary>Растение дошло до полного роста.</summary>
        public bool IsFullyGrown => growth >= 1f;
        /// <summary>Initialized уже пришло.</summary>
        public bool IsInitialized => initRaised;
        /// <summary>Видимый уровень детализации показывает форму, соответствующую текущему возрасту
        /// (точную или плавный переход, который этот возраст покрывает).</summary>
        public bool IsGeometryCurrent
        {
            get
            {
                if (inst == null || !isActiveAndEnabled || !lodGroup) return false;
                int lod = Application.isPlaying ? Mathf.Clamp(lastCur, 0, 3) : CurrentLod();
                return Staleness(lod, AgeDays) <= 1e-9;
            }
        }

        /// <summary>Задать долю роста 0…1. immediate — видимую форму собрать сразу и точно (без плавного догона).</summary>
        public void SetGrowth(float value, bool immediate = false)
        {
            if (float.IsNaN(value)) return;
            float g = Clamp01(value);
            bool changed = g != growth;
            if (!changed && !immediate) return;
            growth = g;
            AfterStateChange(changed, immediate);
        }

        /// <summary>Задать возраст в днях роста (0…GrowthDuration). immediate — сразу и точно.</summary>
        public void SetAge(double days, bool immediate = false)
        {
            if (double.IsNaN(days)) return;
            double d = GrowthDuration;
            SetGrowth(d > 0 ? (float)(days / d) : (days > 0 ? 1f : 0f), immediate);
        }

        /// <summary>Прибавить к возрасту days дней роста (отрицательное — назад). Меш догоняет плавно.</summary>
        public void AdvanceAge(double days)
        {
            if (days == 0 || double.IsNaN(days)) return;
            SetAge(AgeDays + days);
        }

        /// <summary>Что есть у растения сейчас: рост, возраст, длительность, бутоны, цветки, плоды. Считается
        /// по виду, зерну и возрасту (не по мешу) — одинаково на любом уровне детализации.</summary>
        public PlantDevelopment GetDevelopment()
        {
            if (!SyncInstance()) return new PlantDevelopment { growth = growth };
            var d = Development.Census(inst, AgeDays);
            d.growth = growth;
            return d;
        }

        /// <summary>Процедурное состояние экземпляра для сохранения (плагин ничего не пишет на диск).</summary>
        public PlantState GetState()
        {
            SyncInstance();
            return new PlantState
            {
                format = PlantState.CurrentFormat,
                species = species,
                speciesName = species ? species.name : null,
                speciesHash = PlantState.HashOf(species),
                generator = Builder.GeneratorVersion,
                seed = seed,
                growth = growth,
                ageDays = AgeDays,
                support = support,
                wallDistance = wallDistance,
                detail = detail,
                mode = Mode,
                daysPerSecond = daysPerSecond,
                paused = growthPaused,
            };
        }

        /// <summary>Восстановить экземпляр из состояния — сразу и точно, без плавного догона.
        /// species — вид, если в состоянии нет ссылки на ассет. Поиск стены выключается: берётся сохранённое расстояние.</summary>
        public void ApplyState(in PlantState state, PlantSpecies species = null)
        {
            var sp = species ? species : state.species;
            if (!sp) throw new ArgumentException("Plant Forge: в состоянии нет вида — передайте species", nameof(species));
            bool changed = sp != this.species || state.seed != seed || Clamp01(state.growth) != growth || state.support != support
                || state.wallDistance != wallDistance || (state.detail > 0 ? state.detail : 1f) != detail;
            SetFields(state, sp);
            AfterStateChange(changed, true);
        }

        void SetFields(in PlantState s, PlantSpecies sp)
        {
            species = sp;
            seed = s.seed;
            growth = Clamp01(s.growth);
            startGrowth = growth;
            support = s.support;
            wallDistance = s.wallDistance;
            findWall = false;
            detail = s.detail > 0 ? s.detail : 1f;
            Mode = s.mode;
            daysPerSecond = s.daysPerSecond;
            growthPaused = s.paused;
            playStarted = true;
        }

        static float Clamp01(float v) => float.IsNaN(v) ? 0f : Mathf.Clamp01(v);

        void AfterStateChange(bool changed, bool immediate)
        {
            bool built = false;
            if (immediate) built = ShowNow();
            else if (changed && isActiveAndEnabled && initRaised && !IsGeometryCurrent) geometryAwaited = true;
            if (changed) StateChanged?.Invoke(this);
            CheckFull();
            if (built && initRaised) { geometryAwaited = false; GeometryReady?.Invoke(this); }
        }

        void CheckFull()
        {
            bool full = IsFullyGrown;
            if (full && !lastFull) FullyGrown?.Invoke(this);
            lastFull = full;
        }

        void RaiseEvents()
        {
            CheckFull();
            if (!initRaised)
            {
                if (inst != null && IsGeometryCurrent) { initRaised = true; geometryAwaited = false; Initialized?.Invoke(this); }
                return;
            }
            if (geometryAwaited && IsGeometryCurrent) { geometryAwaited = false; GeometryReady?.Invoke(this); }
        }

        /// <summary>Сразу и точно: видимый уровень и его соседи — на текущий возраст, остальные очищены (дособерутся,
        /// когда понадобятся). Устаревшая форма не мелькает. true — что-то собрано.</summary>
        bool ShowNow()
        {
            if (!isActiveAndEnabled) { MarkDirty(); return false; }
            if (!lodGroup) Setup();
            if (!SyncInstance()) { ClearMeshes(); return false; }
            var env = Env();
            double age = AgeDays;
            lastAge = age;
            growDir = 0;
            movedAt = float.NegativeInfinity;
            if (!Application.isPlaying) { Refresh(true); return true; }
            EnsureSize(age, env, false);
            var cam = Camera.main;
            int cur = cam ? ShownLod(cam) : Mathf.Clamp(lastCur, 0, 3);
            int calc = cam ? LodForCamera(cam) : cur;
            for (int lod = 0; lod < 4; lod++)
            {
                CancelPending(lod);
                if (Math.Abs(lod - cur) <= 1 || lod == calc) BuildLod(lod, age, age, env);
                else
                {
                    dirty[lod] = true;
                    builtAge[lod] = double.NaN;
                    morphA[lod] = double.NaN;
                    tris[lod] = 0;
                    if (meshes[lod]) meshes[lod].Clear();
                }
            }
            if (lastCur < 0) lastCur = cur;
            return true;
        }

        // ---------- жизненный цикл ----------
        void Awake()
        {
            // в игре растение начинает с семечка (или с «Начать с») — один раз, при появлении
            if (Application.isPlaying && growOnPlay && !playStarted) { growth = Mathf.Clamp01(startGrowth); playStarted = true; }
        }
        void OnEnable()
        {
            lastFull = IsFullyGrown;
            Setup();
            if (findWall && support == SupportMode.Wall) FindWall();
            MarkDirty();
            if (Application.isPlaying) PlayTick();
            else Refresh(true);
        }
        void OnDestroy()
        {
            for (int i = 0; i < 4; i++) { if (meshes[i]) DestroyObj(meshes[i]); if (spare[i]) DestroyObj(spare[i]); }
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
            if (Application.isPlaying)
            {
                if (growOnPlay && !growthPaused && growth < 1f && Days > 0)
                    growth = Mathf.Min(1f, growth + (float)(daysPerSecond * Time.deltaTime / Days));
                PlayTick();
                RaiseEvents();
                return;
            }
            Refresh(false);
            RaiseEvents();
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
                filters[i] = mf;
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
        /// <summary>Опора для сборки без лишних выделений памяти; изменилась — все уровни к пересборке.</summary>
        PlantEnv Env()
        {
            double z = support == SupportMode.Wall ? -Mathf.Max(0.003f, wallDistance) : double.NaN;
            if (double.IsNaN(z) ? !double.IsNaN(envZ) : z != envZ)
            {
                envZ = z;
                envCache = double.IsNaN(z) ? null : PlantEnv.Wall(z);
                MarkDirty();
            }
            return envCache;
        }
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

        void ClearMeshes()
        {
            if (cleared) return;
            for (int i = 0; i < 4; i++) if (meshes[i]) meshes[i].Clear();
            cleared = true;
        }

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

        /// <summary>Привести меши к текущему росту. all = true — все уровни сразу и точно; false — один отставший уровень (сначала видимый).</summary>
        public void Refresh(bool all)
        {
            if (!lodGroup) Setup();
            if (!SyncInstance()) { ClearMeshes(); return; }
            var env = Env();
            double age = AgeDays, days = Math.Max(1e-6, Days), lead = Math.Max(1e-6, rebuildStep * days);
            growDir = all || double.IsNaN(lastAge) ? 0 : age > lastAge ? 1 : age < lastAge ? -1 : 0;
            lastAge = age;
            EnsureSize(age, env, false);
            int cur = preferredLod >= 0 ? Mathf.Clamp(preferredLod, 0, 3) : CurrentLod();
            for (int n = 0; n < 4; n++)
            {
                int lod = (cur + n) % 4;
                if (!all && !NeedsBuild(lod, age, lead, lod == cur ? lead : Math.Max(0.03 * days, lead * 8))) continue;
                if (all && !dirty[lod] && builtAge[lod] == age) continue;
                BuildLod(lod, age, all ? age : Target(age, days, lead), env);
                if (!all) break;            // по уровню за вызов, остальное догонит следующий
            }
            for (int lod = 0; lod < 4; lod++) ApplyShown(lod, age);
        }

        /// <summary>На какой возраст собирать меш: пока растёт — чуть впереди, иначе — точно.</summary>
        double Target(double age, double days, double lead) => growDir > 0 ? Math.Min(days, age + lead) : age;

        /// <summary>Пора ли пересобрать уровень. tolerance — допустимое отставание (у видимого уровня — один шаг: тогда меш собирается заранее).</summary>
        bool NeedsBuild(int lod, double age, double lead, double tolerance)
        {
            double T = builtAge[lod];
            if (dirty[lod] || double.IsNaN(T)) return true;
            if (growDir == 0) return Math.Abs(age - T) > 1e-9 || !double.IsNaN(morphA[lod]) || !double.IsNaN(pendB[lod]);   // рост стоит — довести точно (и без второй формы)
            if (!double.IsNaN(pendB[lod])) return false;                                        // следующий кадр уже собран
            if (tolerance > lead * 1.5) return Math.Abs(age - T) >= tolerance;                 // невидимый уровень — реже
            return growDir > 0 ? age >= T - 0.35 * lead || age < T - 4 * lead : Math.Abs(age - T) >= lead;
        }

        // ---------- в игре: общая очередь пересборок и плавный рост ----------
        void PlayTick()
        {
            if (!lodGroup) Setup();
            if (!SyncInstance()) { ClearMeshes(); return; }
            var env = Env();
            double age = AgeDays, days = Math.Max(1e-6, Days), lead = Math.Max(1e-6, rebuildStep * days);
            int dir = double.IsNaN(lastAge) ? 0 : age > lastAge ? 1 : age < lastAge ? -1 : 0;
            float now = Time.unscaledTime;
            if (dir != 0) { moveDir = dir; movedAt = now; }
            growDir = dir != 0 ? dir : now - movedAt < SettleSeconds ? moveDir : 0;
            lastAge = age;
            EnsureSize(age, env, true);
            Camera cam = Camera.main;
            int cur = preferredLod >= 0 ? Mathf.Clamp(preferredLod, 0, 3) : ShownLod(cam);
            bool vis = renderers[cur] && renderers[cur].isVisible;
            float near = cam ? Mathf.Min(1f, ScreenHeight(cam)) : 0.5f;
            leadScale = vis ? Mathf.Clamp(0.15f / Mathf.Max(near, 1e-3f), 1f, 6f) : 6f;
            lead *= leadScale;
            waitSince[MeasureJob] = -1;
            double hiddenStep = Math.Max(0.03 * days, 8 * rebuildStep * days);
            // уровень, на который растение перейдёт в этом кадре (выросло или камера подошла), — собрать до того,
            // как Unity его покажет: иначе при плавном переходе мелькнёт устаревшая форма
            if (cam && (vis || InView(cam)))
            {
                int calc = LodForCamera(cam);
                EnsureShown(calc, age, lead, days, env);
                if (calc != cur) EnsureShown(cur, age, lead, days, env);
            }
            bool switched = cur != lastCur;
            lastCur = cur;
            float onScreen = vis ? 1f + 6f * near : 0.1f;
            for (int lod = 0; lod < 4; lod++)
            {
                double T = builtAge[lod];
                // видимого уровня ещё нет или он только что вышел на экран устаревшим — сразу и точно на текущий возраст
                bool stale = switched && !double.IsNaN(T) && !dirty[lod] && Math.Abs(age - T) > 1.5 * lead;
                if (lod == cur && (double.IsNaN(T) || stale))
                {
                    BuildLod(lod, age, age, env);
                    continue;
                }
                // видимый уровень сильно отстал (рост перескочил или очередь не успевала) — сразу, но с плавным догоном
                if (lod == cur && !dirty[lod] && Math.Abs(age - T) > 0.1 * days)
                {
                    BuildLod(lod, age, Target(age, days, lead), env);
                    continue;
                }
                // соседние уровни (на них растение перейдёт) держим почти свежими, дальние — реже
                bool next = Math.Abs(lod - cur) == 1;
                // растущее растение переходит на подробный уровень (cur − 1) — его держим таким же свежим, как видимый
                double tol = lod == cur || lod == cur - 1 ? lead : next ? 3 * lead : hiddenStep;
                if (!NeedsBuild(lod, age, lead, tol)) { waitSince[lod] = -1; continue; }
                // видимый уровень не ждёт дольше четверти секунды, даже если очередь не успевает: рост не замирает
                if (lod == cur && vis && Waited(lod) > MaxWaitFrames) { BuildLod(lod, age, Target(age, days, lead), env); continue; }
                // приоритет: крупнее на экране, сильнее опоздал и дольше ждёт — раньше (никто не ждёт вечно)
                double late = double.IsNaN(T) || dirty[lod] ? 4 : Math.Max(0, age - T + 0.35 * lead) / tol + (growDir == 0 ? 0.5 : 0);
                float weight = lod == cur ? onScreen : next ? 0.25f * onScreen : 0.03f;
                float patience = lod == cur ? (vis ? 0.05f : 0.01f) : next ? 0.01f : 0.002f;
                PlantForgeBudget.Request(this, lod, (float)(1 + late) * weight + Waited(lod) * patience);
            }
            for (int lod = Math.Max(0, cur - 1); lod <= Math.Min(3, cur + 1); lod++) ApplyShown(lod, age);
        }

        /// <summary>Насколько форма уровня отстаёт от возраста age (меш с двумя формами покрывает отрезок своих возрастов).</summary>
        double Staleness(int lod, double age)
        {
            double T = builtAge[lod];
            if (dirty[lod] || double.IsNaN(T)) return double.PositiveInfinity;
            double a = morphA[lod];
            if (!double.IsNaN(a)) return Math.Max(0, Math.Max(age - T, a - age));
            return Math.Abs(age - T);
        }

        // уровень, который вот-вот покажут (растение входит в кадр или переходит на другой уровень), собирается сразу —
        // но не дольше SyncMilliseconds за кадр (хотя бы одно растение), чтобы резкий поворот камеры не давал рывка кадра
        public static double SyncMilliseconds = 4;
        static int syncFrame = -1;
        static readonly Stopwatch syncWatch = new Stopwatch();
        static readonly Plane[] frustum = new Plane[6];
        static int frustumFrame = -1;
        bool InView(Camera cam)
        {
            if (frustumFrame != Time.frameCount) { GeometryUtility.CalculateFrustumPlanes(cam, frustum); frustumFrame = Time.frameCount; }
            var r = renderers[Mathf.Clamp(lastCur, 0, 3)];
            var b = r ? r.bounds : new Bounds(transform.position, Vector3.one * (float)size);
            b.Expand((float)size * 0.5f);
            return GeometryUtility.TestPlanesAABB(frustum, b);
        }
        void EnsureShown(int lod, double age, double lead, double days, PlantEnv env)
        {
            if (Staleness(lod, age) <= 0.35 * lead || !double.IsNaN(pendB[lod]) && pendA[lod] <= age + 1e-9) return;
            if (syncFrame != Time.frameCount) { syncFrame = Time.frameCount; syncWatch.Reset(); }
            else if (syncWatch.Elapsed.TotalMilliseconds >= SyncMilliseconds) return;
            syncWatch.Start();
            BuildLod(lod, age, Target(age, days, lead), env);
            syncWatch.Stop();
        }

        /// <summary>Сколько кадров задание уже ждёт в очереди.</summary>
        int Waited(int job)
        {
            if (waitSince[job] < 0) waitSince[job] = Time.frameCount;
            return Time.frameCount - waitSince[job];
        }

        /// <summary>Какой уровень на экране: тот, что Unity показала в прошлом кадре (при плавном переходе их два —
        /// берём тот, что выбрала бы камера), а если растение не видно — тот, что выберет камера.</summary>
        int ShownLod(Camera cam)
        {
            int calc = cam ? LodForCamera(cam) : 0, shown = -1;
            for (int i = 0; i < 4; i++)
                if (renderers[i] && renderers[i].isVisible && (shown < 0 || i == calc)) shown = i;
            return shown >= 0 ? shown : calc;
        }

        /// <summary>Задание из общей очереди: пересобрать уровень (0–3) или пересчитать размер. true — сделано.</summary>
        internal bool RunJob(int job)
        {
            if (inst == null || !isActiveAndEnabled) return false;
            double age = AgeDays, days = Math.Max(1e-6, Days), lead = Math.Max(1e-6, rebuildStep * days) * leadScale;
            if (job == MeasureJob)
            {
                if (SizeAge(age) == sizeAge) return false;
                EnsureSize(age, Env(), true);
                return true;
            }
            double target = Target(age, days, lead);
            if (!dirty[job])
            {
                // рост стоит — нужна точная форма: и при собранной заранее паре (её ключевой кадр уже не наступит)
                if (growDir == 0) { if (Math.Abs(age - builtAge[job]) <= 1e-9 && double.IsNaN(morphA[job]) && double.IsNaN(pendB[job])) return false; }
                else if (builtAge[job] == target || !double.IsNaN(pendB[job])) return false;
            }
            BuildLod(job, age, target, Env());
            return true;
        }

        /// <summary>Возраст, в котором меряется размер: текущий, округлённый вверх до 2 % роста (Builder.SizeAge).</summary>
        double SizeAge(double age) => Builder.SizeAge(age, Days);

        /// <summary>Размер для текущего шага роста (сразу, без очереди: от него зависит детализация меша).</summary>
        void EnsureSize(double age, PlantEnv env, bool prebuild)
        {
            double sa = SizeAge(age);
            if (sa != sizeAge) MeasureSize(sa, age, env, prebuild);
        }

        void MeasureSize(double sizeAt, double age, PlantEnv env, bool prebuild)
        {
            var b = Builder.MeasurePlant(inst, sizeAt, env);
            size = Builder.PlantSize(b);
            sizeAge = sizeAt;
            waitSince[MeasureJob] = -1;
            if (b.Valid) center = new Vector3((float)(b.min.x + b.max.x) * 0.5f, (float)(b.min.y + b.max.y) * 0.5f, (float)(b.min.z + b.max.z) * 0.5f);
            if (!lodGroup) return;
            lodGroup.localReferencePoint = center;
            lodGroup.size = (float)size;
            // с новым размером Unity может уже в этом кадре показать другой уровень — собрать его заранее
            if (prebuild && Application.isPlaying) PrebuildIncoming(age, env);
        }

        void PrebuildIncoming(double age, PlantEnv env)
        {
            var cam = Camera.main;
            if (!cam || lastCur < 0 || inst == null) return;
            int calc = LodForCamera(cam);
            double days = Math.Max(1e-6, Days), lead = Math.Max(1e-6, rebuildStep * days) * leadScale;
            if (calc != lastCur && InView(cam)) EnsureShown(calc, age, lead, days, env);
        }

        /// <summary>Видимый размер уровня в возрасте age: по прямой от того, что было видно при сборке, к размеру меша
        /// в его возрасте. Дальше своего возраста меш не тянется: если пересборка запоздала, растение ждёт её, а не угадывает.</summary>
        Vector3 ShownExtent(int lod, double age)
        {
            if (!double.IsNaN(morphA[lod])) return Vector3.Lerp(morphExt[lod], meshExt[lod], MorphT(lod, age));
            double T = builtAge[lod], a0 = dispAge[lod];
            if (!interpolate || !(T - a0 > 1e-9)) return meshExt[lod];     // NaN не проходит сравнения
            float f = (float)Math.Max(0, Math.Min(1, (age - a0) / (T - a0)));
            return dispExt[lod] + (meshExt[lod] - dispExt[lod]) * f;
        }

        /// <summary>Доля перехода меша уровня от формы «сейчас» к форме «на вырост» в возрасте age.
        /// Дальше своего возраста меш не тянется: если пересборка запоздала, растение ждёт её, а не угадывает.</summary>
        float MorphT(int lod, double age)
        {
            double a = morphA[lod], b = builtAge[lod];
            return b - a > 1e-9 ? (float)Math.Max(0, Math.Min(1, (age - a) / (b - a))) : 1f;
        }

        /// <summary>Показать уровень в возрасте age: у меша с двумя формами — передать шейдеру долю перехода,
        /// у обычного — растянуть дочерний объект под видимый размер.</summary>
        void ApplyShown(int lod, double age)
        {
            var r = renderers[lod];
            if (!r) return;
            if (!double.IsNaN(pendB[lod]) && age >= pendA[lod] - 1e-9) SwapPending(lod);
            if (!double.IsNaN(morphA[lod]))
            {
                float t = MorphT(lod, age);
                if (t != morphShown[lod]) { SetMorph(r, t); morphShown[lod] = t; }
                if (r.transform.localScale != Vector3.one) r.transform.localScale = Vector3.one;
                return;
            }
            ApplyScale(lod, age);
        }

        /// <summary>Поставить заранее собранный ключевой кадр: он начинается с той формы, к которой пришёл прежний.</summary>
        void SwapPending(int lod)
        {
            (meshes[lod], spare[lod]) = (spare[lod], meshes[lod]);
            if (filters[lod]) filters[lod].sharedMesh = meshes[lod];
            builtAge[lod] = pendB[lod];
            morphA[lod] = pendMorph[lod] ? pendA[lod] : double.NaN;
            morphExt[lod] = pendExtA[lod];
            meshExt[lod] = pendExtB[lod];
            tris[lod] = pendTris[lod];
            morphShown[lod] = -1;
            dispAge[lod] = double.NaN;
            pendB[lod] = double.NaN;
            Rebuilt?.Invoke();
        }

        void CancelPending(int lod)
        {
            if (double.IsNaN(pendB[lod])) return;
            pendB[lod] = double.NaN;
            if (spare[lod]) spare[lod].Clear();
        }

        static void SetMorph(MeshRenderer r, float t)
        {
#if UNITY_6000_3_OR_NEWER
            r.SetShaderUserValue((uint)Mathf.RoundToInt(Mathf.Clamp01(t) * 65535f));
#else
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetFloat(MorphId, t);
            r.SetPropertyBlock(mpb);
#endif
        }

        /// <summary>Растянуть дочерний объект уровня под видимый размер (запасной путь для обычного меша).</summary>
        void ApplyScale(int lod, double age)
        {
            var r = renderers[lod];
            if (!r) return;
            Vector3 e = ShownExtent(lod, age), m = meshExt[lod];
            var sc = new Vector3(Ratio(e.x, m.x), Ratio(e.y, m.y), support == SupportMode.Wall ? 1f : Ratio(e.z, m.z));
            var t = r.transform;
            if (t.localScale != sc) t.localScale = sc;
        }

        static float Ratio(float shown, float mesh) => mesh > 1e-4f && shown > 1e-5f ? Mathf.Clamp(shown / mesh, 0.4f, 1.4f) : 1f;

        /// <summary>Собрать следующий устаревший уровень (для плавной работы конструктора). false — всё собрано.</summary>
        public bool BuildNextDirty()
        {
            if (!SyncInstance()) return false;
            var env = Env();
            for (int n = 0; n < 4; n++) if (dirty[n] || double.IsNaN(builtAge[n])) { BuildLod(n, AgeDays, AgeDays, env); return true; }
            return false;
        }

        /// <summary>Собрать уровень lod на возраст target (сейчас возраст age). Видимый размер продолжается от того, что было видно.</summary>
        void BuildLod(int lod, double age, double target, PlantEnv env)
        {
            bool grow = interpolate && target > age + 1e-9;
            if (!meshes[lod]) Setup();
            double T0 = builtAge[lod];
            // ключевые кадры: следующая пара начинается с прежней цели T0 (её и видно в момент смены) и ставится, когда возраст до неё дойдёт
            if (grow && morphing && !dirty[lod] && !double.IsNaN(T0) && T0 > age - (target - age) && T0 < target - 1e-9 && double.IsNaN(pendB[lod]))
            {
                var A = sharedA ??= new MeshBuilder();
                var Bn = shared ??= new MeshBuilder();
                plan ??= new BuildPlan();
                var m = spare[lod];
                if (!m) { m = spare[lod] = new Mesh { name = "Plant Forge LOD" + lod + " (next)", hideFlags = HideFlags.DontSave }; m.MarkDynamic(); }
                bool ok = Builder.BuildMorph(inst, T0, target, lod, size, detail, env, A, Bn, plan);
                if (ok) { PlantMesh.ApplyMorph(Bn, A, m); pendExtA[lod] = Ext(A); morphBuilt++; }
                else { PlantMesh.Apply(Bn, m); morphFailed++; }
                pendA[lod] = T0; pendB[lod] = target; pendMorph[lod] = ok; pendExtB[lod] = Ext(Bn); pendTris[lod] = Bn.Tris;
                waitSince[lod] = -1;
                cleared = false;
                ApplyShown(lod, age);       // момент смены уже настал (пересборка запоздала) — сразу
                return;
            }
            CancelPending(lod);
            bool cont = grow && !dirty[lod] && !double.IsNaN(builtAge[lod]);
            Vector3 shown = cont ? ShownExtent(lod, age) : Vector3.zero;
            var B = shared ??= new MeshBuilder();
            if (!meshes[lod]) Setup();
            bool morph = false;
            if (grow && morphing)
            {
                // две формы одной сетки: «на вырост» (target) и «сейчас» (age) — шейдер ведёт каждую вершину между ними
                var A = sharedA ??= new MeshBuilder();
                plan ??= new BuildPlan();
                morph = Builder.BuildMorph(inst, age, target, lod, size, detail, env, A, B, plan);
                if (morph) { PlantMesh.ApplyMorph(B, A, meshes[lod]); morphExt[lod] = Ext(A); morphBuilt++; }
                else morphFailed++;
            }
            else Builder.BuildMesh(inst, target, lod, size, detail, env, B);
            if (!morph) PlantMesh.Apply(B, meshes[lod]);
            tris[lod] = B.Tris;
            cleared = false;
            meshExt[lod] = Ext(B);
            builtAge[lod] = target;
            morphA[lod] = morph ? age : double.NaN;
            morphShown[lod] = -1;
            waitSince[lod] = -1;
            dispAge[lod] = !morph && cont && shown.y > 0 ? age : double.NaN;
            dispExt[lod] = shown;
            dirty[lod] = false;
            ApplyShown(lod, age);
            Rebuilt?.Invoke();
        }

        static Vector3 Ext(MeshBuilder B) =>
            B.HasBounds ? new Vector3((float)(B.max.x - B.min.x), (float)Math.Max(0.01, B.max.y), (float)(B.max.z - B.min.z)) : Vector3.zero;

        /// <summary>Отдельная копия меша уровня lod в текущем возрасте (для запекания).</summary>
        public Mesh BakeLod(int lod)
        {
            if (!SyncInstance()) return null;
            var B = new MeshBuilder();
            var env = Env();
            double age = AgeDays, s = Builder.PlantSize(Builder.MeasurePlant(inst, SizeAge(age), env));
            Builder.BuildMesh(inst, age, lod, s, detail, env, B);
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
