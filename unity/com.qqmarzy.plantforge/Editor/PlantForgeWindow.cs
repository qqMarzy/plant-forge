// ============================================================================
//  Plant Forge · окно-конструктор вида растения
//
//  Слева — дерево частей вида (ось, лист, цветок, плод, колючки), в центре —
//  живой 3D-просмотр с ростом, зерном и уровнями детализации, справа —
//  параметры выбранной части, собранные из схемы (подписи, диапазоны,
//  подсказки, разброс и кривые по положению на родителе).
//  Правки идут через Undo Unity; растения этого вида в сцене обновляются сразу,
//  а в файл .plant вид пишется по «Сохранить».
// ============================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace PlantForge.Editor
{
    public sealed class PlantForgeWindow : EditorWindow
    {
        const string PresetsFolder = "Packages/com.qqmarzy.plantforge/Presets";
        static readonly string[] LodNames = { "Авто", "0 · вблизи", "1 · средне", "2 · далеко", "3 · силуэт" };
        static readonly Dictionary<string, Color> TypeColors = new Dictionary<string, Color>
        {
            ["axis"] = new Color(0.62f, 0.55f, 0.36f), ["leaf"] = new Color(0.42f, 0.7f, 0.32f),
            ["flower"] = new Color(0.93f, 0.6f, 0.75f), ["fruit"] = new Color(0.86f, 0.3f, 0.24f),
            ["spines"] = new Color(0.75f, 0.75f, 0.7f),
        };

        [SerializeField] PlantSpecies asset;
        [SerializeField] string savedJson = "";      // вид на диске в нормальном виде (для «есть изменения»)
        [SerializeField] string fileJson = "";       // текст файла как есть (чтобы вернуть ассет при отказе от правок)
        [SerializeField] bool pushedToAsset;
        [SerializeField] PlantEditState state;
        [SerializeField] string selected = "";
        [SerializeField] int seed = 7;
        [SerializeField] float growth = 1;
        [SerializeField] int lodMode = -1;
        [SerializeField] bool wallOn, windOn, highlightOn = true, liveScene = true;
        [SerializeField] List<string> closedGroups = new List<string>();

        Species work;
        PlantPreview preview;
        bool pushPending, frameSoon, playing;
        string lastUndoKey;
        double lastUndoTime, lastBuildMs, lastTick;
        readonly Dictionary<int, Part> idToPart = new Dictionary<int, Part>();
        readonly List<(ParamDef def, VisualElement row)> rows = new List<(ParamDef, VisualElement)>();
        bool suppressSelect;

        // элементы
        ObjectField speciesField;
        TextField nameField;
        TreeView tree;
        ScrollView paramsView;
        IMGUIContainer previewBox;
        Slider growthSlider;
        Label growthLabel, statsLabel;
        Button playButton;
        IntegerField seedField;
        VisualElement addRow;
        Toggle wallToggle;

        // ---------- открытие ----------
        [MenuItem("Window/Plant Forge/Конструктор растений", priority = 2000)]
        public static PlantForgeWindow ShowWindow()
        {
            bool had = HasOpenInstances<PlantForgeWindow>();
            var w = GetWindow<PlantForgeWindow>();
            if (!had) w.minSize = new Vector2(900, 520);
            w.UpdateTitle();
            return w;
        }

        public static void Open(PlantSpecies s)
        {
            var w = ShowWindow();
            w.Load(s);
            w.Focus();
        }

        // Unity 6.4 сменила подпись: вместо int — EntityId
        [OnOpenAsset(0)]
#if UNITY_6000_4_OR_NEWER
        static bool OnOpenAsset(EntityId entityId, int line)
#else
        static bool OnOpenAsset(int instanceId, int line)
#endif
        {
            if (Selection.activeObject is PlantSpecies s && AssetDatabase.GetAssetPath(s).EndsWith(".plant", StringComparison.OrdinalIgnoreCase))
            {
                Open(s);
                return true;
            }
            return false;
        }

        // ---------- жизненный цикл ----------
        void OnEnable()
        {
            if (!state) { state = CreateInstance<PlantEditState>(); state.hideFlags = HideFlags.HideAndDontSave; }
            if (!string.IsNullOrEmpty(state.json))
            {
                try { work = Species.FromJson(state.json); } catch { work = null; }
            }
            if (work == null && asset) { work = asset.Species.DeepClone(); state.json = savedJson = work.ToJsonText(); fileJson = asset.Json; }
            // сравниваем всегда в одном виде записи JSON
            if (!string.IsNullOrEmpty(savedJson)) { try { savedJson = Species.FromJson(savedJson).ToJsonText(); } catch { } }
            if (work != null) hasUnsavedChanges = state.json != savedJson && !(asset == null && string.IsNullOrEmpty(savedJson));
            saveChangesMessage = "Вид растения изменён. Сохранить изменения?";
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update += Tick;
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= Tick;
            preview?.Dispose();
            preview = null;
        }

        void OnDestroy()
        {
            if (state) DestroyImmediate(state);
        }

        public override void SaveChanges()
        {
            Save();
            base.SaveChanges();
        }

        public override void DiscardChanges()
        {
            if (asset && pushedToAsset) { asset.Json = fileJson; pushedToAsset = false; }
            RefreshScenePlants();
            base.DiscardChanges();
        }

        // ---------- загрузка и сохранение ----------
        void Load(PlantSpecies s)
        {
            if (s == asset && work != null) return;
            if (hasUnsavedChanges && asset)
            {
                int r = EditorUtility.DisplayDialogComplex("Plant Forge", $"Сохранить изменения в «{asset.name}»?", "Сохранить", "Отмена", "Не сохранять");
                if (r == 1) { speciesField?.SetValueWithoutNotify(asset); return; }
                if (r == 0) Save(); else if (pushedToAsset) { asset.Json = fileJson; pushedToAsset = false; RefreshScenePlants(); }
            }
            asset = s;
            work = s ? s.Species.DeepClone() : Schema.NewSpecies();
            fileJson = s ? s.Json : "";
            pushedToAsset = false;
            state.json = savedJson = work.ToJsonText();
            Undo.ClearUndo(state);
            selected = work.root.id;
            hasUnsavedChanges = false;
            wallOn = Climbs(work);
            wallToggle?.SetValueWithoutNotify(wallOn);
            preview?.SetWall(wallOn, 0.18f);
            frameSoon = true;
            pushPending = true;
            RebuildAll();
        }

        static bool Climbs(Species s)
        {
            bool c = false;
            Schema.Walk(s.root, (p, _, __) => { if (p.type == "axis" && Schema.BaseNum(p, "climb") > 0) c = true; });
            return c;
        }

        static bool CanWriteInPlace(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".plant", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.StartsWith("Assets/")) return true;
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            return info != null && (info.source == UnityEditor.PackageManager.PackageSource.Embedded || info.source == UnityEditor.PackageManager.PackageSource.Local);
        }

        void Save()
        {
            if (work == null) return;
            string path = asset ? AssetDatabase.GetAssetPath(asset) : null;
            if (!CanWriteInPlace(path)) { SaveAs(); return; }
            File.WriteAllText(path, state.json, new System.Text.UTF8Encoding(false));
            savedJson = fileJson = state.json;
            pushedToAsset = false;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            hasUnsavedChanges = false;
            UpdateTitle();
        }

        void SaveAs()
        {
            if (work == null) return;
            string folder = "Assets";
            if (asset)
            {
                var p = AssetDatabase.GetAssetPath(asset);
                if (p.StartsWith("Assets/")) folder = Path.GetDirectoryName(p).Replace('\\', '/');
            }
            string path = EditorUtility.SaveFilePanelInProject("Сохранить вид растения", work.name, "plant", "Куда сохранить вид", folder);
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllText(path, state.json, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var a = AssetDatabase.LoadAssetAtPath<PlantSpecies>(path);
            if (asset && asset != a && pushedToAsset) asset.Json = fileJson;      // старый файл не трогаем
            asset = a;
            savedJson = fileJson = state.json;
            pushedToAsset = false;
            hasUnsavedChanges = false;
            speciesField?.SetValueWithoutNotify(a);
            UpdateTitle();
            EditorGUIUtility.PingObject(a);
        }

        void NewFromTemplate(PlantSpecies template)
        {
            var s = template ? template.Species.DeepClone() : Schema.NewSpecies();
            string path = EditorUtility.SaveFilePanelInProject("Новый вид растения", template ? s.name : "Новый вид", "plant", "Где создать новый вид", "Assets");
            if (string.IsNullOrEmpty(path)) return;
            s.id = "";
            File.WriteAllText(path, s.ToJsonText(), new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Load(AssetDatabase.LoadAssetAtPath<PlantSpecies>(path));
            speciesField?.SetValueWithoutNotify(asset);
        }

        static List<PlantSpecies> Templates()
        {
            var r = new List<PlantSpecies>();
            if (!AssetDatabase.IsValidFolder(PresetsFolder)) return r;
            foreach (var g in AssetDatabase.FindAssets("t:PlantSpecies", new[] { PresetsFolder }))
            {
                var s = AssetDatabase.LoadAssetAtPath<PlantSpecies>(AssetDatabase.GUIDToAssetPath(g));
                if (s) r.Add(s);
            }
            return r;
        }

        // ---------- правка ----------
        Part Selected()
        {
            if (work == null) return null;
            var (p, _) = Schema.FindPart(work.root, selected);
            return p ?? work.root;
        }

        /// <summary>Любая правка вида: запомнить для Undo (подряд идущие правки одного параметра — одним шагом), изменить, применить.</summary>
        void Change(string key, string label, Action mutate, bool tree = false, bool panel = false)
        {
            if (work == null) return;
            double now = EditorApplication.timeSinceStartup;
            if (key != lastUndoKey || now - lastUndoTime > 1.5) Undo.RecordObject(state, "Plant Forge: " + label);
            lastUndoKey = key;
            lastUndoTime = now;
            mutate();
            sizeStaleAt = now;
            state.json = work.ToJsonText();
            hasUnsavedChanges = asset == null || state.json != savedJson;
            pushPending = true;
            UpdateTitle();
            if (tree) RebuildTree();
            if (panel) RebuildParams(); else RefreshVisibility();
        }

        void OnUndoRedo()
        {
            if (!state || work == null) return;
            if (state.json == work.ToJsonText()) return;
            try { work = Species.FromJson(state.json); } catch { return; }
            hasUnsavedChanges = asset == null || state.json != savedJson;
            lastUndoKey = null;
            pushPending = true;
            RebuildAll();
        }

        void Push()
        {
            pushPending = false;
            if (work == null) return;
            var sw = Stopwatch.StartNew();
            preview?.SetJson(state.json);
            if (!asset) return;
            if (liveScene && hasUnsavedChanges)
            {
                if (asset.Json != state.json) { asset.Json = state.json; pushedToAsset = true; RefreshScenePlants(); }
            }
            else if (pushedToAsset)
            {
                asset.Json = fileJson;
                pushedToAsset = false;
                RefreshScenePlants();
            }
            lastBuildMs = sw.Elapsed.TotalMilliseconds;
        }

        void RefreshScenePlants()
        {
            if (!asset) return;
#if UNITY_6000_6_OR_NEWER
            var all = Object.FindObjectsByType<GrowingPlant>();
#else
            var all = Object.FindObjectsByType<GrowingPlant>(FindObjectsSortMode.None);
#endif
            foreach (var p in all)
                if (p.species == asset) p.Refresh(false);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        void UpdateTitle()
        {
            if (work != null && state) hasUnsavedChanges = state.json != savedJson && !(asset == null && string.IsNullOrEmpty(savedJson));
            string n = work != null ? work.name : "Plant Forge";
            titleContent = new GUIContent(n, PlantForgeIcons.Species);
        }

        // ---------- такт редактора ----------
        void Tick()
        {
            if (preview == null || work == null) return;
            if (pushPending) Push();
            bool repaint = false;
            double now = EditorApplication.timeSinceStartup;
            float dt = (float)Math.Min(0.1, Math.Max(0, now - lastTick));
            lastTick = now;
            if (playing)
            {
                growth = Mathf.Min(1f, growth + dt / 7f);
                if (growth >= 1f) { playing = false; if (playButton != null) playButton.text = "▶"; }
                growthSlider?.SetValueWithoutNotify(growth);
                ApplyGrowth();
                repaint = true;
            }
            var sw = Stopwatch.StartNew();
            if (preview.Tick()) { repaint = true; lastBuildMs = sw.Elapsed.TotalMilliseconds; }
            if (frameSoon && !preview.Plant.HasDirtyLods) { frameSoon = false; preview.Frame(); repaint = true; }
            if (sizeStaleAt >= 0 && now - sizeStaleAt > 0.6) { sizeStaleAt = -1; if (sizeInfo?.panel != null) UpdateSizeInfo(); }
            if (windOn || (highlightOn && selected != work.root.id)) repaint = true;
            if (repaint) { previewBox?.MarkDirtyRepaint(); UpdateStats(); }
        }

        void ApplyGrowth()
        {
            if (preview == null) return;
            preview.Plant.growth = growth;
            if (growthLabel != null) growthLabel.text = $"{growth * preview.Plant.Days:0.#} из {preview.Plant.Days:0.#} дн";
        }

        void ApplyHighlight()
        {
            if (preview == null || work == null) return;
            var inst = preview.Plant.Instance;
            int idx = 0;
            if (highlightOn && inst != null && selected != work.root.id) inst.partIndex.TryGetValue(selected, out idx);
            preview.Plant.SetHighlight(idx, idx > 0 ? 0.85f : 0f);
        }

        void ApplyWind()
        {
            Shader.SetGlobalVector("_PFWind", windOn ? new Vector4(0.92f, 0.38f, 1f, 0.4f) : Vector4.zero);
        }

        void UpdateStats()
        {
            if (statsLabel == null || preview == null) return;
            var p = preview.Plant;
            if (growthLabel != null) growthLabel.text = $"{growth * p.Days:0.#} из {p.Days:0.#} дн";
            statsLabel.text = $"Органов: {p.Organs}   ·   треугольники: {p.Triangles(0):N0} / {p.Triangles(1):N0} / {p.Triangles(2):N0} / {p.Triangles(3):N0}   ·   на экране: {LodNames[preview.ShownLod + 1]}   ·   размер {p.Size:0.00} м   ·   сборка {lastBuildMs:0.0} мс";
        }

        // ---------- интерфейс ----------
        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            var uss = AssetDatabase.LoadAssetAtPath<StyleSheet>("Packages/com.qqmarzy.plantforge/Editor/PlantForge.uss");
            if (uss) root.styleSheets.Add(uss);
            root.AddToClassList("pf-root");

            // панель инструментов
            var bar = new Toolbar();
            speciesField = new ObjectField { objectType = typeof(PlantSpecies), allowSceneObjects = false, value = asset };
            speciesField.AddToClassList("pf-species-field");
            speciesField.RegisterValueChangedCallback(e => Load(e.newValue as PlantSpecies));
            bar.Add(speciesField);
            var newMenu = new ToolbarMenu { text = "Новый" };
            newMenu.menu.AppendAction("Пустой вид", _ => NewFromTemplate(null));
            foreach (var t in Templates())
            {
                var tt = t;
                newMenu.menu.AppendAction("Из шаблона/" + t.name, _ => NewFromTemplate(tt));
            }
            bar.Add(newMenu);
            bar.Add(new ToolbarButton(Save) { text = "Сохранить", tooltip = "Записать вид в файл .plant (Ctrl+S)" });
            bar.Add(new ToolbarButton(SaveAs) { text = "Сохранить как…" });
            bar.Add(new ToolbarSpacer { flex = true });
            var live = new ToolbarToggle { text = "Живая сцена", value = liveScene, tooltip = "Растения этого вида в сцене сразу показывают правки (до сохранения)" };
            live.RegisterValueChangedCallback(e => { liveScene = e.newValue; pushPending = true; });
            bar.Add(live);
            bar.Add(new ToolbarButton(ToScene) { text = "В сцену", tooltip = "Посадить растение этого вида в сцену (в центр вида сцены)" });
            bar.Add(new ToolbarButton(Bake) { text = "Запечь…", tooltip = "Сохранить растение в текущем возрасте как префаб с четырьмя уровнями детализации" });
            root.Add(bar);

            var split = new TwoPaneSplitView(0, 250, TwoPaneSplitViewOrientation.Horizontal);
            split.AddToClassList("pf-grow");
            root.Add(split);

            // слева: название и дерево частей
            var left = new VisualElement();
            left.AddToClassList("pf-left");
            nameField = new TextField("Вид") { isDelayed = true };
            nameField.RegisterValueChangedCallback(e => { if (work != null && e.newValue != work.name) Change("name", "название", () => work.name = e.newValue); });
            left.Add(nameField);
            tree = new TreeView { fixedItemHeight = 22, selectionType = SelectionType.Single, reorderable = false };
            tree.AddToClassList("pf-tree");
            tree.makeItem = MakeTreeRow;
            tree.bindItem = BindTreeRow;
            tree.selectionChanged += _ => OnTreeSelect();
            tree.RegisterCallback<ValidateCommandEvent>(e => { if (IsTreeCommand(e.commandName)) e.StopPropagation(); });
            tree.RegisterCallback<ExecuteCommandEvent>(e => { if (IsTreeCommand(e.commandName)) { OnTreeCommand(e.commandName); e.StopPropagation(); } });
            left.Add(tree);
            addRow = new VisualElement();
            addRow.AddToClassList("pf-add-row");
            left.Add(addRow);
            var ops = new VisualElement();
            ops.AddToClassList("pf-ops-row");
            ops.Add(new Button(Duplicate) { text = "Копия", tooltip = "Дублировать часть вместе с вложенными" });
            ops.Add(new Button(DeletePart) { text = "Удалить" });
            ops.Add(new Button(() => Move(-1)) { text = "▲", tooltip = "Выше среди соседей" });
            ops.Add(new Button(() => Move(1)) { text = "▼", tooltip = "Ниже среди соседей" });
            left.Add(ops);
            split.Add(left);

            var split2 = new TwoPaneSplitView(1, 380, TwoPaneSplitViewOrientation.Horizontal);
            split.Add(split2);

            // центр: просмотр
            var center = new VisualElement();
            center.AddToClassList("pf-center");
            previewBox = new IMGUIContainer(OnPreviewGUI);
            previewBox.AddToClassList("pf-preview");
            center.Add(previewBox);
            center.Add(MakePreviewControls());
            statsLabel = new Label();
            statsLabel.AddToClassList("pf-stats");
            center.Add(statsLabel);
            split2.Add(center);

            // справа: параметры
            paramsView = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            paramsView.AddToClassList("pf-params");
            split2.Add(paramsView);

            root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.S && (e.ctrlKey || e.commandKey)) { Save(); e.StopPropagation(); }
                else if (e.keyCode == KeyCode.F && !(e.target is TextField)) { preview?.Frame(); previewBox.MarkDirtyRepaint(); }
            }, TrickleDown.TrickleDown);

            if (preview == null) preview = new PlantPreview();
            preview.forcedLod = lodMode;
            preview.Plant.seed = seed;
            preview.SetWall(wallOn, 0.18f);
            if (work == null) Load(asset);
            else { pushPending = true; frameSoon = true; RebuildAll(); }
            ApplyGrowth();
            ApplyWind();
        }

        VisualElement MakePreviewControls()
        {
            var box = new VisualElement();
            box.AddToClassList("pf-controls");
            var line1 = new VisualElement();
            line1.AddToClassList("pf-line");
            playButton = new Button(() =>
            {
                playing = !playing;
                if (playing && growth >= 0.999f) growth = 0;
                playButton.text = playing ? "❚❚" : "▶";
            }) { text = "▶", tooltip = "Вырастить с нуля" };
            line1.Add(playButton);
            growthSlider = new Slider("Рост", 0, 1) { value = growth };
            growthSlider.AddToClassList("pf-growth");
            growthSlider.RegisterValueChangedCallback(e => { growth = e.newValue; playing = false; playButton.text = "▶"; ApplyGrowth(); });
            line1.Add(growthSlider);
            growthLabel = new Label();
            growthLabel.AddToClassList("pf-days");
            line1.Add(growthLabel);
            box.Add(line1);

            var line2 = new VisualElement();
            line2.AddToClassList("pf-line");
            seedField = new IntegerField("Зерно") { value = seed };
            seedField.AddToClassList("pf-seed");
            seedField.RegisterValueChangedCallback(e => { seed = e.newValue; if (preview != null) preview.Plant.seed = seed; });
            line2.Add(seedField);
            line2.Add(new Button(() => { seedField.value = UnityEngine.Random.Range(1, 99999); }) { text = "Другое", tooltip = "Случайное зерно: другое растение того же вида" });
            var lod = new DropdownField("Детализация", LodNames.ToList(), lodMode + 1);
            lod.AddToClassList("pf-lod");
            lod.RegisterValueChangedCallback(e => { lodMode = LodNames.ToList().IndexOf(e.newValue) - 1; if (preview != null) preview.forcedLod = lodMode; previewBox.MarkDirtyRepaint(); });
            line2.Add(lod);
            wallToggle = new Toggle { text = "Стена", value = wallOn, tooltip = "Опора позади растения: лазающие ползут по ней" };
            wallToggle.RegisterValueChangedCallback(e => { wallOn = e.newValue; preview?.SetWall(wallOn, 0.18f); frameSoon = true; if (sizeInfo?.panel != null) UpdateSizeInfo(); });
            line2.Add(wallToggle);
            var windT = new Toggle { text = "Ветер", value = windOn };
            windT.RegisterValueChangedCallback(e => { windOn = e.newValue; ApplyWind(); });
            line2.Add(windT);
            var hl = new Toggle { text = "Подсветка", value = highlightOn, tooltip = "Подсвечивать выбранную часть" };
            hl.RegisterValueChangedCallback(e => { highlightOn = e.newValue; ApplyHighlight(); });
            line2.Add(hl);
            box.Add(line2);
            return box;
        }

        void RebuildAll()
        {
            if (tree == null || work == null) return;
            nameField.SetValueWithoutNotify(work.name);
            speciesField.SetValueWithoutNotify(asset);
            RebuildTree();
            RebuildParams();
            UpdateTitle();
        }

        // ---------- дерево частей ----------
        VisualElement MakeTreeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("pf-tree-row");
            var dot = new VisualElement();
            dot.AddToClassList("pf-dot");
            row.Add(dot);
            var name = new Label();
            name.AddToClassList("pf-tree-name");
            row.Add(name);
            var type = new Label();
            type.AddToClassList("pf-tree-type");
            row.Add(type);
            row.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                if (!(row.userData is Part p) || work == null) return;
                SelectPart(p);
                foreach (var t in Schema.Types[p.type].children)
                {
                    string tt = t;
                    evt.menu.AppendAction("Добавить внутрь/" + Schema.Types[t].label, _ => AddPart(tt));
                }
                evt.menu.AppendSeparator();
                var normal = DropdownMenuAction.Status.Normal;
                var off = DropdownMenuAction.Status.Disabled;
                evt.menu.AppendAction("Копировать часть", _ => CopyPart(p));
                evt.menu.AppendAction("Вставить внутрь", _ => PastePart(), CanPaste(p) ? normal : off);
                evt.menu.AppendAction("Дублировать", _ => Duplicate(), p == work.root ? off : normal);
                evt.menu.AppendAction("Удалить", _ => DeletePart(), p == work.root ? off : normal);
            }));
            return row;
        }

        void SelectPart(Part p)
        {
            if (p == null || p.id == selected) return;
            selected = p.id;
            int key = idToPart.FirstOrDefault(kv => kv.Value == p).Key;
            if (key > 0) { suppressSelect = true; tree.SetSelectionById(key); suppressSelect = false; }
            RebuildAddButtons();
            RebuildParams();
            ApplyHighlight();
            previewBox?.MarkDirtyRepaint();
        }

        // ---------- копирование частей (между видами тоже: через буфер обмена) ----------
        const string ClipHeader = "plant-forge/part@1";

        void CopyPart(Part p)
        {
            EditorGUIUtility.systemCopyBuffer = ClipHeader + "\n" + Json.Write(p.ToJson(), true);
        }

        static Part ClipPart()
        {
            var t = EditorGUIUtility.systemCopyBuffer;
            if (string.IsNullOrEmpty(t) || !t.StartsWith(ClipHeader)) return null;
            try { return Json.Parse(t.Substring(ClipHeader.Length)) is JObj j ? Part.FromJson(j) : null; }
            catch { return null; }
        }

        bool CanPaste(Part target)
        {
            var c = ClipPart();
            return c != null && target != null && Array.IndexOf(Schema.Types[target.type].children, c.type) >= 0;
        }

        void PastePart()
        {
            var target = Selected();
            var c = ClipPart();
            if (c == null || target == null || Array.IndexOf(Schema.Types[target.type].children, c.type) < 0) return;
            var np = SpeciesEdit.CloneWithNewIds(c);
            Change("struct", "вставка части", () => target.children.Add(np));
            selected = np.id;
            RebuildTree();
            RebuildParams();
        }

        static bool IsTreeCommand(string c) => c == "Copy" || c == "Paste" || c == "Duplicate" || c == "Delete" || c == "SoftDelete";

        void OnTreeCommand(string c)
        {
            var p = Selected();
            if (p == null) return;
            switch (c)
            {
                case "Copy": CopyPart(p); break;
                case "Paste": PastePart(); break;
                case "Duplicate": Duplicate(); break;
                default: DeletePart(); break;
            }
        }

        void BindTreeRow(VisualElement e, int index)
        {
            var p = tree.GetItemDataForIndex<Part>(index);
            if (p == null) return;
            e.Q(className: "pf-dot").style.backgroundColor = TypeColors.TryGetValue(p.type, out var c) ? c : Color.gray;
            e.Q<Label>(className: "pf-tree-name").text = string.IsNullOrEmpty(p.name) ? Schema.Types[p.type].label : p.name;
            e.Q<Label>(className: "pf-tree-type").text = Schema.Types[p.type].label.ToLowerInvariant();
            e.userData = p;
            e.tooltip = Schema.Types[p.type].about;
        }

        void RebuildTree()
        {
            if (tree == null || work == null) return;
            idToPart.Clear();
            int next = 1, selId = 1;
            TreeViewItemData<Part> Make(Part p)
            {
                int id = next++;
                idToPart[id] = p;
                if (p.id == selected) selId = id;
                var kids = p.children.Select(Make).ToList();
                return new TreeViewItemData<Part>(id, p, kids);
            }
            var items = new List<TreeViewItemData<Part>> { Make(work.root) };
            suppressSelect = true;
            tree.SetRootItems(items);
            tree.Rebuild();
            tree.ExpandAll();
            tree.SetSelectionById(selId);
            suppressSelect = false;
            RebuildAddButtons();
        }

        void OnTreeSelect()
        {
            if (suppressSelect) return;
            int i = tree.selectedIndex;
            if (i < 0) return;
            var p = tree.GetItemDataForIndex<Part>(i);
            if (p == null || p.id == selected) return;
            selected = p.id;
            RebuildAddButtons();
            RebuildParams();
            ApplyHighlight();
            previewBox?.MarkDirtyRepaint();
        }

        void RebuildAddButtons()
        {
            if (addRow == null) return;
            addRow.Clear();
            var p = Selected();
            if (p == null) return;
            foreach (var t in Schema.Types[p.type].children)
            {
                string type = t;
                var b = new Button(() => AddPart(type)) { text = "+ " + Schema.Types[t].label, tooltip = "Добавить внутрь «" + (string.IsNullOrEmpty(p.name) ? p.type : p.name) + "»: " + Schema.Types[t].about };
                addRow.Add(b);
            }
        }

        void AddPart(string type)
        {
            var parent = Selected();
            if (parent == null) return;
            var np = Schema.NewPart(type);
            Change("struct", "новая часть", () => parent.children.Add(np));
            selected = np.id;
            RebuildTree();
            RebuildParams();
        }

        void Duplicate()
        {
            var p = Selected();
            if (p == null || p == work.root) return;
            var (_, parent) = Schema.FindPart(work.root, p.id);
            var c = SpeciesEdit.CloneWithNewIds(p);
            c.name = p.name + " (копия)";
            Change("struct", "копия части", () => parent.children.Insert(parent.children.IndexOf(p) + 1, c));
            selected = c.id;
            RebuildTree();
            RebuildParams();
        }

        void DeletePart()
        {
            var p = Selected();
            if (p == null || p == work.root) return;
            var (_, parent) = Schema.FindPart(work.root, p.id);
            Change("struct", "удаление части", () => parent.children.Remove(p));
            selected = parent.id;
            RebuildTree();
            RebuildParams();
        }

        void Move(int d)
        {
            var p = Selected();
            if (p == null || p == work.root) return;
            var (_, parent) = Schema.FindPart(work.root, p.id);
            int i = parent.children.IndexOf(p), j = i + d;
            if (j < 0 || j >= parent.children.Count) return;
            Change("struct", "порядок частей", () => { parent.children.RemoveAt(i); parent.children.Insert(j, p); });
            RebuildTree();
        }

        // ---------- параметры ----------
        void RebuildParams()
        {
            if (paramsView == null || work == null) return;
            paramsView.Clear();
            rows.Clear();
            var part = Selected();
            if (part == null) return;
            bool isRoot = part == work.root;
            var T = Schema.Types[part.type];

            var head = new VisualElement();
            head.AddToClassList("pf-head");
            var title = new Label(T.label + (isRoot ? " · основа растения" : ""));
            title.AddToClassList("pf-head-type");
            head.Add(title);
            var pname = new TextField("Имя части") { value = part.name, isDelayed = true };
            pname.RegisterValueChangedCallback(e => Change(part.id + ".name", "имя части", () => part.name = e.newValue, tree: true));
            head.Add(pname);
            var about = new Label(T.about);
            about.AddToClassList("pf-about");
            head.Add(about);
            if (isRoot)
            {
                var sabout = new TextField("Описание вида") { value = work.about, multiline = true, isDelayed = true };
                sabout.AddToClassList("pf-species-about");
                sabout.RegisterValueChangedCallback(e => Change("about", "описание", () => work.about = e.newValue));
                head.Add(sabout);
                head.Add(SizeTool());
            }
            paramsView.Add(head);

            foreach (var g in Schema.Groups)
            {
                var defs = Schema.ParamDefs(part.type, isRoot).Where(d => d.group == g.id).ToList();
                if (defs.Count == 0) continue;
                var fold = new Foldout { text = g.label, value = !closedGroups.Contains(g.id) };
                fold.AddToClassList("pf-group");
                string gid = g.id;
                fold.RegisterValueChangedCallback(e =>
                {
                    if (e.target != fold) return;
                    if (e.newValue) closedGroups.Remove(gid); else if (!closedGroups.Contains(gid)) closedGroups.Add(gid);
                });
                foreach (var d in defs)
                {
                    var row = MakeRow(part, d);
                    fold.Add(row);
                    rows.Add((d, row));
                }
                paramsView.Add(fold);
            }
            RefreshVisibility();
        }

        // ---------- размер всего растения ----------
        Label sizeInfo;
        static bool sizeByWidth;
        double sizeStaleAt = -1;
        VisualElement SizeTool()
        {
            var box = new VisualElement();
            box.AddToClassList("pf-size");
            sizeInfo = new Label();
            sizeInfo.AddToClassList("pf-size-info");
            box.Add(sizeInfo);
            var line = new VisualElement();
            line.AddToClassList("pf-size-line");
            var mode = new DropdownField(new List<string> { "Высота", "Ширина" }, sizeByWidth ? 1 : 0);
            mode.AddToClassList("pf-size-mode");
            var val = new FloatField();
            val.AddToClassList("pf-size-value");
            var (h0, w0) = UpdateSizeInfo();
            val.SetValueWithoutNotify((float)Math.Round(sizeByWidth ? w0 : h0, 2));
            mode.RegisterValueChangedCallback(e =>
            {
                sizeByWidth = mode.index == 1;
                var (h, w) = UpdateSizeInfo();
                val.SetValueWithoutNotify((float)Math.Round(sizeByWidth ? w : h, 2));
            });
            var unit = new Label("м");
            unit.AddToClassList("pf-size-unit");
            var fit = new Button(() =>
            {
                if (work == null || !(val.value > 0.001f)) return;
                double k = SpeciesEdit.FitScale(work, val.value, sizeByWidth, SizeEnv());
                if (Math.Abs(k - 1) < 1e-4) return;
                Change("scale", "размер растения", () => SpeciesEdit.Scale(work, k), panel: true);
            }) { text = "Подогнать", tooltip = "Сделать всё растение целиком больше или меньше (все размеры в метрах), чтобы взрослое было такой высоты или ширины. Форма и число органов не меняются" };
            line.Add(mode); line.Add(val); line.Add(unit); line.Add(fit);
            box.Add(line);
            return box;
        }
        PlantEnv SizeEnv() => wallOn ? PlantEnv.Wall(-0.18) : null;
        (double, double) UpdateSizeInfo()
        {
            if (work == null || sizeInfo == null) return (0, 0);
            var (h, w) = SpeciesEdit.MeasureAdult(work, SizeEnv());
            sizeInfo.text = $"Взрослое растение: высота {h:0.00} м · ширина {w:0.00} м" + (wallOn ? " (у стены)" : "");
            return (h, w);
        }

        void RefreshVisibility()
        {
            var part = Selected();
            if (part == null) return;
            foreach (var (d, row) in rows)
            {
                bool show = d.show == null || d.show(k => Schema.BaseParam(part, k));
                row.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        VisualElement MakeRow(Part part, ParamDef d)
        {
            var row = new VisualElement();
            row.AddToClassList("pf-row");
            var line = new VisualElement();
            line.AddToClassList("pf-row-line");
            row.Add(line);
            var label = new Label(d.label) { tooltip = d.hint ?? "" };
            label.AddToClassList("pf-label");
            label.EnableInClassList("pf-set", SpeciesEdit.IsSet(part, d.key));
            line.Add(label);
            string key = part.id + "." + d.key;
            void Mark() => label.EnableInClassList("pf-set", SpeciesEdit.IsSet(part, d.key));

            switch (d.type)
            {
                case "number":
                case "angle":
                case "int":
                {
                    bool log = d.IsRelative && d.type != "int";
                    float ToS(double v) => log ? Mathf.Log((float)Math.Max(d.min, v)) : (float)v;
                    double FromS(float s) => log ? Math.Exp(s) : s;
                    double Snap(double v)
                    {
                        if (d.type == "int") return Math.Round(v);
                        if (log) { double e = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(v) + 1e-12)) - 2); return Math.Round(v / e) * e; }
                        return d.step > 0 ? Math.Round(v / d.step) * d.step : v;
                    }
                    var slider = new Slider(ToS(d.min), ToS(d.max)) { value = ToS(SpeciesEdit.Base(part, d.key)) };
                    slider.AddToClassList("pf-slider");
                    var field = new FloatField { value = (float)SpeciesEdit.Base(part, d.key) };
                    field.AddToClassList("pf-field");
                    slider.RegisterValueChangedCallback(e =>
                    {
                        double v = Math.Max(d.min, Math.Min(d.max, Snap(FromS(e.newValue))));
                        field.SetValueWithoutNotify((float)v);
                        Change(key, d.label, () => SpeciesEdit.SetBase(part, d.key, v));
                        Mark();
                    });
                    field.RegisterValueChangedCallback(e =>
                    {
                        double v = Math.Max(d.min, Math.Min(d.max, d.type == "int" ? Math.Round(e.newValue) : e.newValue));
                        field.SetValueWithoutNotify((float)v);
                        slider.SetValueWithoutNotify(ToS(v));
                        Change(key, d.label, () => SpeciesEdit.SetBase(part, d.key, v));
                        Mark();
                    });
                    line.Add(slider);
                    line.Add(field);
                    var u = new Label(d.unit ?? "");
                    u.AddToClassList("pf-unit");
                    line.Add(u);
                    break;
                }
                case "color":
                {
                    var cf = new ColorField { value = SpeciesEdit.HexToColor(SpeciesEdit.BaseRaw(part, d.key) as string), showAlpha = false, hdr = false };
                    cf.AddToClassList("pf-color");
                    cf.RegisterValueChangedCallback(e => { Change(key, d.label, () => SpeciesEdit.SetBase(part, d.key, SpeciesEdit.ColorToHex(e.newValue))); Mark(); });
                    line.Add(cf);
                    break;
                }
                case "enum":
                {
                    var vals = d.options.Select(o => o[0]).ToList();
                    var labels = d.options.Select(o => o[1]).ToList();
                    int idx = Math.Max(0, vals.IndexOf(SpeciesEdit.BaseRaw(part, d.key) as string));
                    var dd = new DropdownField(labels, idx);
                    dd.AddToClassList("pf-enum");
                    dd.RegisterValueChangedCallback(e =>
                    {
                        int i = labels.IndexOf(e.newValue);
                        if (i < 0) return;
                        Change(key, d.label, () => SpeciesEdit.SetBase(part, d.key, vals[i]));
                        Mark();
                    });
                    line.Add(dd);
                    break;
                }
                case "bool":
                {
                    var tg = new Toggle { value = SpeciesEdit.BaseRaw(part, d.key) is bool b && b };
                    tg.AddToClassList("pf-bool");
                    tg.RegisterValueChangedCallback(e => { Change(key, d.label, () => SpeciesEdit.SetBase(part, d.key, e.newValue)); Mark(); });
                    line.Add(tg);
                    break;
                }
                case "curve":
                {
                    var pts = Schema.ToCurve(SpeciesEdit.BaseRaw(part, d.key));
                    var on = new Toggle { text = "своя кривая", value = pts != null, tooltip = "Задать свою кривую" };
                    on.AddToClassList("pf-bool");
                    line.Add(on);
                    var ce = new CurveEditor(1.6f);
                    ce.SetPoints(pts ?? new List<double[]> { new[] { 0.0, 1.0 }, new[] { 0.5, 1.0 }, new[] { 1.0, 0.7 } });
                    ce.style.display = pts != null ? DisplayStyle.Flex : DisplayStyle.None;
                    on.RegisterValueChangedCallback(e =>
                    {
                        ce.style.display = e.newValue ? DisplayStyle.Flex : DisplayStyle.None;
                        Change(key, d.label, () => { if (e.newValue) SpeciesEdit.SetBase(part, d.key, Schema.FromCurve(ce.Points)); else SpeciesEdit.Reset(part, d.key); });
                        Mark();
                    });
                    ce.Changed += (p, end) => { Change(key, d.label, () => SpeciesEdit.SetBase(part, d.key, Schema.FromCurve(p))); Mark(); };
                    row.Add(ce);
                    break;
                }
            }

            // разброс: у каждого органа своё значение
            if (d.vary)
            {
                var vf = new FloatField { value = (float)SpeciesEdit.Var(part, d.key), tooltip = d.IsRelative ? "Разброс: доля значения (0.2 — ±20%)" : "Разброс: доля всего диапазона (0.1 — ±10% диапазона)" };
                vf.AddToClassList("pf-var");
                vf.RegisterValueChangedCallback(e =>
                {
                    float v = Mathf.Clamp01(Mathf.Abs(e.newValue));
                    vf.SetValueWithoutNotify(v);
                    Change(key + ".var", d.label + " — разброс", () => SpeciesEdit.SetVar(part, d.key, Math.Round(v, 3)));
                    Mark();
                });
                var pm = new Label("±");
                pm.AddToClassList("pf-pm");
                line.Add(pm);
                line.Add(vf);
            }

            // кривая по положению на родителе
            if (d.curve)
            {
                var cpts = SpeciesEdit.Curve(part, d.key);
                var ce = new CurveEditor(2f);
                ce.SetPoints(cpts);
                ce.style.display = cpts != null ? DisplayStyle.Flex : DisplayStyle.None;
                var cb = new Button { text = "∿", tooltip = "Множитель по положению на родителе (слева — у основания, справа — у верхушки). Двойной щелчок — точка, правый щелчок по точке — убрать" };
                cb.AddToClassList("pf-curve-btn");
                cb.EnableInClassList("pf-on", cpts != null);
                cb.clicked += () =>
                {
                    bool show = ce.style.display == DisplayStyle.None;
                    ce.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                    cb.EnableInClassList("pf-on", show);
                    if (!show) { Change(key + ".curve", d.label + " — кривая", () => SpeciesEdit.SetCurve(part, d.key, null)); Mark(); }
                    else if (SpeciesEdit.Curve(part, d.key) == null) { Change(key + ".curve", d.label + " — кривая", () => SpeciesEdit.SetCurve(part, d.key, ce.Points)); Mark(); }
                };
                ce.Changed += (p, end) => { Change(key + ".curve", d.label + " — кривая", () => SpeciesEdit.SetCurve(part, d.key, p)); Mark(); };
                line.Add(cb);
                row.Add(ce);
            }

            row.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                evt.menu.AppendAction("Сбросить «" + d.label + "»", _ =>
                {
                    Change(key + ".reset", "сброс", () => SpeciesEdit.Reset(part, d.key), panel: true);
                }, SpeciesEdit.IsSet(part, d.key) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            }));
            return row;
        }

        // ---------- просмотр ----------
        void OnPreviewGUI()
        {
            if (preview == null) return;
            var r = new Rect(0, 0, previewBox.contentRect.width, previewBox.contentRect.height);
            if (r.width < 8 || r.height < 8) return;
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.type)
            {
                case EventType.MouseDown when r.Contains(e.mousePosition):
                    GUIUtility.hotControl = id;
                    if (e.clickCount == 2) preview.Frame();
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (e.button == 0 && !e.alt)
                    {
                        preview.yaw += e.delta.x * 0.45f;
                        preview.pitch = Mathf.Clamp(preview.pitch + e.delta.y * 0.35f, -15f, 88f);
                    }
                    else
                    {
                        var rot = Quaternion.Euler(preview.pitch, preview.yaw, 0);
                        float k = preview.distance * 0.0016f;
                        preview.pivot += (rot * Vector3.left * e.delta.x + rot * Vector3.up * e.delta.y) * k;
                    }
                    e.Use();
                    previewBox.MarkDirtyRepaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
                case EventType.ScrollWheel when r.Contains(e.mousePosition):
                    preview.distance = Mathf.Clamp(preview.distance * (1f + e.delta.y * 0.035f), 0.05f, 300f);
                    e.Use();
                    previewBox.MarkDirtyRepaint();
                    break;
                case EventType.Repaint:
                    ApplyHighlight();
                    var tex = preview.Render(r);
                    GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, false);
                    GUI.Label(new Rect(8, 6, 420, 20), $"{LodNames[preview.ShownLod + 1]} · {preview.Plant.Triangles(preview.ShownLod):N0} треуг.", EditorStyles.whiteMiniLabel);
                    break;
            }
        }

        // ---------- в сцену и запекание ----------
        bool EnsureSavedAsset(string what)
        {
            if (asset && !hasUnsavedChanges) return true;
            if (!EditorUtility.DisplayDialog("Plant Forge", $"Чтобы {what}, вид нужно сохранить в файл. Сохранить сейчас?", "Сохранить", "Отмена")) return false;
            Save();
            return asset && !hasUnsavedChanges;
        }

        void ToScene()
        {
            if (!EnsureSavedAsset("посадить растение в сцену")) return;
            var go = new GameObject(asset.name);
            Undo.RegisterCreatedObjectUndo(go, "Plant Forge: растение в сцену");
            var sv = SceneView.lastActiveSceneView;
            if (sv) go.transform.position = new Vector3(sv.pivot.x, 0, sv.pivot.z);
            var gp = go.AddComponent<GrowingPlant>();
            gp.species = asset;
            gp.seed = seed;
            gp.growth = growth;
            gp.support = wallOn ? GrowingPlant.SupportMode.Wall : GrowingPlant.SupportMode.None;
            gp.findWall = wallOn;
            gp.MarkDirty();
            gp.Refresh(true);
            Selection.activeGameObject = go;
            if (sv) sv.FrameSelected();
        }

        void Bake()
        {
            if (work == null) return;
            var prefab = PlantBaker.Bake(work, string.IsNullOrEmpty(work.name) ? "Растение" : work.name, seed, growth, wallOn ? PlantEnv.Wall(-0.18) : null);
            if (prefab) { EditorGUIUtility.PingObject(prefab); Selection.activeObject = prefab; }
        }
    }
}
