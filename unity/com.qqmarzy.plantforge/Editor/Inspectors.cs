// Plant Forge · инспекторы: файл вида, вид, растение в сцене
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace PlantForge.Editor
{
    [CustomEditor(typeof(PlantImporter))]
    sealed class PlantImporterEditor : ScriptedImporterEditor
    {
        protected override bool needsApplyRevert => false;
        public override bool showImportedObject => false;

        public override void OnInspectorGUI()
        {
            var s = assetTarget as PlantSpecies;
            if (!s) return;
            PlantSpeciesEditor.Summary(s);
        }
    }

    [CustomEditor(typeof(PlantSpecies))]
    sealed class PlantSpeciesEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI() => Summary((PlantSpecies)target);

        public static void Summary(PlantSpecies s)
        {
            var sp = s.Species;
            int parts = 0;
            Schema.Walk(sp.root, (p, _, __) => parts++);
            EditorGUILayout.LabelField(sp.name, EditorStyles.boldLabel);
            if (!string.IsNullOrEmpty(sp.about)) EditorGUILayout.LabelField(sp.about, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("Частей в виде", parts.ToString());
            EditorGUILayout.Space(4);
            if (GUILayout.Button("Открыть в конструкторе", GUILayout.Height(28))) PlantForgeWindow.Open(s);
        }
    }

    [CustomEditor(typeof(GrowingPlant)), CanEditMultipleObjects]
    sealed class GrowingPlantEditor : UnityEditor.Editor
    {
        void Prop(string name, string label)
        {
            var p = serializedObject.FindProperty(name);
            if (p != null) EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip));
        }

        static void Header(string text)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

        public override void OnInspectorGUI()
        {
            var gp = (GrowingPlant)target;
            serializedObject.Update();
            Prop("species", "Вид");
            Prop("seed", "Зерно");
            Prop("growth", "Рост");

            Header("Рост в игре");
            var grow = serializedObject.FindProperty("growOnPlay");
            EditorGUI.showMixedValue = grow.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int mode = EditorGUILayout.Popup(new GUIContent("Управление ростом", "Само — растёт со скоростью «Дней роста за секунду». Из кода — возраст задаёт игровой код (SetAge, SetGrowth, AdvanceAge, ApplyState)"),
                grow.boolValue ? 0 : 1, new[] { new GUIContent("Само (Auto)"), new GUIContent("Из кода (External)") });
            if (EditorGUI.EndChangeCheck()) grow.boolValue = mode == 0;
            EditorGUI.showMixedValue = false;
            using (new EditorGUI.DisabledScope(!grow.boolValue && !grow.hasMultipleDifferentValues))
            {
                Prop("startGrowth", "Начать с");
                Prop("daysPerSecond", "Дней роста за секунду");
                if (!serializedObject.isEditingMultipleObjects && gp.growOnPlay && gp.Instance != null && gp.daysPerSecond > 0)
                    EditorGUILayout.LabelField(" ", $"вырастет за {(1 - gp.startGrowth) * gp.Days / gp.daysPerSecond:0} с", EditorStyles.miniLabel);
            }

            Header("Опора");
            Prop("support", "Опора");
            Prop("wallDistance", "До стены, м");
            Prop("findWall", "Искать стену");
            Prop("wallMask", "Слои стены");

            Header("Вид в сцене");
            Prop("detail", "Детализация");
            Prop("material", "Материал");
            Prop("impostorMaterial", "Материал плодов");
            Prop("shadows", "Тени");
            Prop("rebuildStep", "Шаг пересборки");
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space(6);
            if (gp.Instance != null)
            {
                EditorGUILayout.LabelField("Возраст", $"{gp.AgeDays:0.#} из {gp.Days:0.#} дн · органов {gp.Organs}");
                EditorGUILayout.LabelField("Треугольники", $"{gp.Triangles(0):N0} / {gp.Triangles(1):N0} / {gp.Triangles(2):N0} / {gp.Triangles(3):N0}");
                EditorGUILayout.LabelField("Размер", $"{gp.Size:0.00} м");
                if (Application.isPlaying && gp.growOnPlay && gp.growth < 1f) Repaint();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.enabled = gp.species;
                if (GUILayout.Button("Конструктор")) PlantForgeWindow.Open(gp.species);
                GUI.enabled = true;
                if (GUILayout.Button("Найти стену"))
                {
                    Undo.RecordObject(gp, "Plant Forge: стена");
                    if (!gp.FindWall()) Debug.Log("Plant Forge: стены позади растения (по −Z, до 3 м) не нашлось", gp);
                    gp.Refresh(true);
                }
                if (GUILayout.Button("Пересобрать")) { gp.MarkDirty(); gp.Refresh(true); }
            }
            if (GUILayout.Button("Запечь в префаб (текущий возраст)") && gp.species)
            {
                var p = PlantBaker.Bake(gp.species.Species, gp.species.name, gp.seed, gp.growth, gp.CurrentEnv());
                if (p) EditorGUIUtility.PingObject(p);
            }
        }
    }
}
