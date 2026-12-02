// Plant Forge · правка значений параметров части (база, разброс, кривая по положению)
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PlantForge.Editor
{
    public static class SpeciesEdit
    {
        public static bool IsSet(Part p, string key) => p.prms != null && p.prms.Has(key);

        public static double Base(Part p, string key) => Schema.BaseNum(p, key);
        public static object BaseRaw(Part p, string key) => Schema.BaseParam(p, key);

        public static double Var(Part p, string key) =>
            p.prms != null && p.prms.Get(key) is JObj o ? Schema.AsNum(o.Get("var")) : 0;

        public static List<double[]> Curve(Part p, string key) =>
            p.prms != null && p.prms.Get(key) is JObj o ? Schema.ToCurve(o.Get("curve")) : null;

        /// <summary>Записать базовое значение, не трогая разброс и кривую.</summary>
        public static void SetBase(Part p, string key, object v)
        {
            if (v is float f) v = (double)f;
            if (v is int i) v = (double)i;
            if (p.prms.Get(key) is JObj o) o["v"] = v;
            else p.prms[key] = v;
        }

        static JObj Expand(Part p, string key)
        {
            if (p.prms.Get(key) is JObj o) return o;
            var e = new JObj();
            e["v"] = Schema.BaseParam(p, key);
            p.prms[key] = e;
            return e;
        }
        static void Collapse(Part p, string key)
        {
            if (!(p.prms.Get(key) is JObj o)) return;
            bool hasVar = Schema.AsNum(o.Get("var")) != 0, hasCurve = o.Get("curve") != null;
            if (!hasVar && !hasCurve) p.prms[key] = o.Get("v");
        }

        public static void SetVar(Part p, string key, double var)
        {
            var o = Expand(p, key);
            if (var == 0) o.Remove("var"); else o["var"] = var;
            Collapse(p, key);
        }

        public static void SetCurve(Part p, string key, List<double[]> pts)
        {
            var o = Expand(p, key);
            if (pts == null || pts.Count == 0) o.Remove("curve"); else o["curve"] = Schema.FromCurve(pts);
            Collapse(p, key);
        }

        public static void Reset(Part p, string key) => p.prms.Remove(key);

        // ---------- цвет ----------
        public static Color HexToColor(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return Color.gray;
            var c = M.HexToRgb(hex);
            return new Color((float)c.x, (float)c.y, (float)c.z, 1);
        }
        public static string ColorToHex(Color c) =>
            "#" + ((int)Mathf.Round(Mathf.Clamp01(c.r) * 255)).ToString("x2") + ((int)Mathf.Round(Mathf.Clamp01(c.g) * 255)).ToString("x2") + ((int)Mathf.Round(Mathf.Clamp01(c.b) * 255)).ToString("x2");

        public static string Fmt(double v, ParamDef d)
        {
            if (d.type == "int") return ((long)System.Math.Round(v)).ToString(CultureInfo.InvariantCulture);
            double a = System.Math.Abs(v);
            string f = a >= 100 ? "0" : a >= 10 ? "0.#" : a >= 1 ? "0.##" : a >= 0.1 ? "0.###" : "0.####";
            return v.ToString(f, CultureInfo.InvariantCulture);
        }

        /// <summary>Глубокая копия части с новыми id (для «Дублировать»).</summary>
        public static Part CloneWithNewIds(Part src)
        {
            var c = src.DeepClone();
            Schema.Walk(c, (q, _, __) => q.id = Schema.NewId(q.type.Substring(0, 1)));
            return c;
        }
    }
}
