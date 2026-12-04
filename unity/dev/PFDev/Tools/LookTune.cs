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

        public static string Dump()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var f in typeof(PlantForge.Editor.PlantForgeLook.Demo).GetFields(BindingFlags.Public | BindingFlags.Static))
                sb.Append(f.Name).Append('=').Append(f.GetValue(null)).Append("; ");
            return sb.ToString();
        }
    }
}
