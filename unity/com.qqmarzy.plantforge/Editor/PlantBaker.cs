// Plant Forge · запекание: растение в заданном возрасте → префаб с LODGroup и четырьмя мешами.
// Запечённое растение не растёт, но качается на ветру и стоит дешевле живого (меши готовы заранее).
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlantForge.Editor
{
    public static class PlantBaker
    {
        public const string Folder = "Assets/Plant Forge";

        /// <summary>Общие материалы-ассеты (на них ссылаются запечённые префабы).</summary>
        public static Material[] Materials()
        {
            string dir = Folder + "/Materials";
            EnsureFolder(dir);
            return new[] { MatAsset(dir + "/Растение.mat", "PlantForge/Plant"), MatAsset(dir + "/Плоды.mat", "PlantForge/PlantImpostor") };
        }

        static Material MatAsset(string path, string shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static GameObject Bake(Species species, string name, int seed, double growth, PlantEnv env)
        {
            string dir = Folder + "/Baked";
            EnsureFolder(dir);
            var inst = Compiler.Compile(species, seed);
            double age = System.Math.Max(0, System.Math.Min(1, growth)) * inst.days;
            double size = Builder.PlantSize(Builder.MeasurePlant(inst, Builder.SizeAge(age, inst.days), env));   // как у GrowingPlant
            string baseName = $"{name} · зерно {seed} · {Mathf.RoundToInt((float)growth * 100)}%";
            string prefabPath = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{baseName}.prefab");
            string meshPath = prefabPath.Substring(0, prefabPath.Length - ".prefab".Length) + " (меши).asset";

            var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
            var group = root.AddComponent<LODGroup>();
            var mats = Materials();
            var lods = new LOD[4];
            var tris = new int[4];
            for (int i = 0; i < 4; i++)
            {
                var B = Builder.BuildMesh(inst, age, i, size, 1, env, null);
                tris[i] = B.Tris;
                var mesh = new Mesh { name = $"{name} LOD{i}" };
                PlantMesh.Apply(B, mesh);
                if (i == 0) AssetDatabase.CreateAsset(mesh, meshPath); else AssetDatabase.AddObjectToAsset(mesh, meshPath);
                var child = new GameObject("LOD" + i);
                child.transform.SetParent(root.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = ShadowCastingMode.On;
                lods[i] = new LOD(i < 3 ? (float)Builder.LODS[i].screen : 0.004f, new Renderer[] { mr });
            }
            group.SetLODs(lods);
            group.fadeMode = LODFadeMode.CrossFade;
            group.animateCrossFading = true;
            group.RecalculateBounds();
            AssetDatabase.SaveAssets();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"Plant Forge: запечено «{prefabPath}», треугольники по уровням: {tris[0]} / {tris[1]} / {tris[2]} / {tris[3]}", prefab);
            return prefab;
        }
    }
}
