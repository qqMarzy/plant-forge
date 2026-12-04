// Подбор чисел пресета «Серый демо-стенд» без перекомпиляции: Set имя значение, потом Apply.
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace PFDev
{
    public static class LookTune
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        public static string Set(string name, string value)
        {
            var f = typeof(PlantForge.Editor.PlantForgeLook.Demo).GetField(name, BindingFlags.Public | BindingFlags.Static);
            if (f == null) return "no field " + name;
            var p = value.Split(',');
            float F(int i) => float.Parse(p[i], C);
            if (f.FieldType == typeof(float)) f.SetValue(null, F(0));
            else if (f.FieldType == typeof(Color)) f.SetValue(null, new Color(F(0), F(1), F(2), p.Length > 3 ? F(3) : 1f));
            else if (f.FieldType == typeof(Vector3)) f.SetValue(null, new Vector3(F(0), F(1), F(2)));
            else return "unsupported " + f.FieldType.Name;
            return $"{name} = {value}";
        }

        public static string Apply() => PlantForge.Editor.PlantForgeLook.ApplyDemo();

        static UnityEngine.Rendering.Universal.ScriptableRendererFeature Ssao()
        {
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (!rp) return null;
            var so = new UnityEditor.SerializedObject(rp);
            var list = so.FindProperty("m_RendererDataList");
            for (int i = 0; list != null && i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue is UnityEngine.Rendering.Universal.ScriptableRendererData rd)
                    foreach (var f in rd.rendererFeatures)
                        if (f && f.GetType().Name == "ScreenSpaceAmbientOcclusion") return f;
            return null;
        }

        /// <summary>Включить/выключить SSAO (для снимка разницы).</summary>
        public static string SsaoOn(bool on)
        {
            var f = Ssao();
            if (!f) return "no ssao";
            f.SetActive(on);
            return "ssao " + on;
        }

        /// <summary>Поле настроек SSAO: m_Settings.имя = значение (bool/float/int).</summary>
        public static string SsaoSet(string name, string value)
        {
            var f = Ssao();
            if (!f) return "no ssao";
            var so = new UnityEditor.SerializedObject(f);
            var p = so.FindProperty("m_Settings." + name);
            if (p == null) return "no field " + name;
            switch (p.propertyType)
            {
                case UnityEditor.SerializedPropertyType.Boolean: p.boolValue = value == "1" || value == "true"; break;
                case UnityEditor.SerializedPropertyType.Float: p.floatValue = float.Parse(value, C); break;
                default: p.intValue = int.Parse(value, C); break;
            }
            so.ApplyModifiedProperties();
            UnityEditor.EditorUtility.SetDirty(f);
            return $"ssao {name} = {value}";
        }

        public static string Dump()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var f in typeof(PlantForge.Editor.PlantForgeLook.Demo).GetFields(BindingFlags.Public | BindingFlags.Static))
                sb.Append(f.Name).Append('=').Append(f.GetValue(null)).Append("; ");
            return sb.ToString();
        }
    }
}
