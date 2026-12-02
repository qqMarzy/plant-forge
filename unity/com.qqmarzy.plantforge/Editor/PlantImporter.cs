// Plant Forge · импорт файлов .plant (JSON вида — тот же формат, что у веб-редактора)
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace PlantForge.Editor
{
    [ScriptedImporter(1, "plant")]
    public sealed class PlantImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string text = File.ReadAllText(ctx.assetPath);
            var asset = ScriptableObject.CreateInstance<PlantSpecies>();
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            try { Species.FromJson(text); }
            catch (Exception e) { ctx.LogImportError($"Plant Forge: файл вида «{ctx.assetPath}» не читается: {e.Message}"); }
            asset.Json = text;
            ctx.AddObjectToAsset("species", asset, PlantForgeIcons.Species);
            ctx.SetMainObject(asset);
        }

        /// <summary>Записать вид в файл .plant и переимпортировать его.</summary>
        public static void Save(string assetPath, Species s)
        {
            File.WriteAllText(assetPath, s.ToJsonText(), new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        [MenuItem("Assets/Create/Plant Forge/Вид растения", priority = 80)]
        static void CreateSpecies() => CreateFile("Новый вид.plant", Schema.NewSpecies().ToJsonText());

        /// <summary>Новый файл в выбранной папке окна Project с переименованием на месте (API отличается по версиям Unity — ищем отражением).</summary>
        public static void CreateFile(string fileName, string content)
        {
            const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var name in new[] { "CreateAssetWithTextContent", "CreateAssetWithContent" })
            {
                var m = typeof(ProjectWindowUtil).GetMethods(S).FirstOrDefault(x =>
                {
                    if (x.Name != name) return false;
                    var p = x.GetParameters();
                    return p.Length == 4 && p[0].ParameterType == typeof(string) && p[1].ParameterType == typeof(string) && p[2].ParameterType == typeof(Texture2D);
                });
                if (m == null) continue;
                m.Invoke(null, new object[] { fileName, content, PlantForgeIcons.Species, null });
                return;
            }
            string folder = "Assets";
            var sel = Selection.activeObject ? AssetDatabase.GetAssetPath(Selection.activeObject) : "";
            if (!string.IsNullOrEmpty(sel)) folder = AssetDatabase.IsValidFolder(sel) ? sel : Path.GetDirectoryName(sel).Replace('\\', '/');
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + fileName);
            File.WriteAllText(path, content, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(path);
            var obj = AssetDatabase.LoadMainAssetAtPath(path);
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }
    }

    /// <summary>Значки Plant Forge (рисуются кодом, без файлов картинок).</summary>
    public static class PlantForgeIcons
    {
        static Texture2D species;
        public static Texture2D Species => species ? species : (species = MakeLeaf());

        static Texture2D MakeLeaf()
        {
            const int N = 32;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "Plant Forge Icon", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[N * N];
            var leaf = new Color(0.36f, 0.62f, 0.27f, 1f);
            var vein = new Color(0.78f, 0.9f, 0.55f, 1f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // лист по диагонали: от черешка (слева снизу) к кончику (справа сверху)
                    float u = (x + y) / (2f * (N - 1)), v = (x - y) / (float)(N - 1);
                    float half = 0.42f * Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Clamp01((u - 0.1f) / 0.86f), 0.8f));
                    float d = Mathf.Abs(v) - half;
                    float a = Mathf.Clamp01(0.5f - d * (N - 1) * 0.7f);
                    var c = Mathf.Abs(v) < 0.035f && u > 0.12f ? vein : leaf;
                    if (u < 0.14f && Mathf.Abs(v) < 0.05f) { c = leaf; a = 1; }   // черешок
                    c.a = u < 0.04f ? 0 : a;
                    px[y * N + x] = c;
                }
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }
    }
}
