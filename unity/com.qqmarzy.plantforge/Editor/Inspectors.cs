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
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var gp = (GrowingPlant)target;
            EditorGUILayout.Space(6);
            if (gp.Instance != null)
            {
                EditorGUILayout.LabelField("Возраст", $"{gp.AgeDays:0.#} из {gp.Days:0.#} дн · органов {gp.Organs}");
                EditorGUILayout.LabelField("Треугольники", $"{gp.Triangles(0):N0} / {gp.Triangles(1):N0} / {gp.Triangles(2):N0} / {gp.Triangles(3):N0}");
                EditorGUILayout.LabelField("Размер", $"{gp.Size:0.00} м");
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
