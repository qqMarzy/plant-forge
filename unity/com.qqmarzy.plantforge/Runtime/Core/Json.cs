// ============================================================================
//  Plant Forge · маленький JSON без зависимостей (объекты — словари с порядком ключей)
// ============================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlantForge
{
    /// <summary>Объект JSON: словарь, который помнит порядок ключей.</summary>
    public sealed class JObj
    {
        readonly List<string> keys = new List<string>();
        readonly Dictionary<string, object> map = new Dictionary<string, object>();
        public IReadOnlyList<string> Keys => keys;
        public int Count => keys.Count;
        public bool Has(string k) => map.ContainsKey(k);
        public object Get(string k) => map.TryGetValue(k, out var v) ? v : null;
        public bool TryGet(string k, out object v) => map.TryGetValue(k, out v);
        public object this[string k]
        {
            get => Get(k);
            set { if (!map.ContainsKey(k)) keys.Add(k); map[k] = value; }
        }
        public bool Remove(string k) { if (!map.Remove(k)) return false; keys.Remove(k); return true; }
        public JObj Clone() => (JObj)Json.DeepClone(this);
    }

    public static class Json
    {
        // ---------- чтение ----------
        public static object Parse(string s)
        {
            int i = 0;
            object v = Value(s, ref i);
            Ws(s, ref i);
            if (i < s.Length) throw new FormatException("JSON: лишние символы в позиции " + i);
            return v;
        }
        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON: неожиданный конец");
            char c = s[i];
            if (c == '{')
            {
                var o = new JObj(); i++; Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true)
                {
                    Ws(s, ref i);
                    string k = Str(s, ref i); Ws(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new FormatException("JSON: ожидалось ':' в позиции " + i);
                    i++;
                    o[k] = Value(s, ref i); Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return o; }
                    throw new FormatException("JSON: ожидалось ',' или '}' в позиции " + i);
                }
            }
            if (c == '[')
            {
                var a = new List<object>(); i++; Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Add(Value(s, ref i)); Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return a; }
                    throw new FormatException("JSON: ожидалось ',' или ']' в позиции " + i);
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (st == i) throw new FormatException("JSON: непонятный символ '" + c + "' в позиции " + i);
            return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("JSON: ожидалась строка в позиции " + i);
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("JSON: строка не закрыта");
        }

        // ---------- запись ----------
        public static string Write(object v, bool pretty = true)
        {
            var sb = new StringBuilder();
            W(sb, v, pretty, 0);
            return sb.ToString();
        }
        public static string Num(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return "0";
            if (d == Math.Floor(d) && Math.Abs(d) < 1e15) return ((long)d).ToString(CultureInfo.InvariantCulture);
            return d.ToString("R", CultureInfo.InvariantCulture);
        }
        static void Ind(StringBuilder sb, bool pretty, int d) { if (!pretty) return; sb.Append('\n'); sb.Append(' ', d * 2); }
        static bool Flat(object v)
        {
            if (v is List<object> l) { foreach (var x in l) if (x is JObj || (x is List<object> ll && !Flat(ll))) return false; return true; }
            if (v is JObj o) { foreach (var k in o.Keys) { var x = o[k]; if (x is JObj || x is List<object>) { if (!(x is List<object> xl && Flat(xl))) return false; } } return o.Count <= 4; }
            return true;
        }
        static void W(StringBuilder sb, object v, bool pretty, int d)
        {
            switch (v)
            {
                case null: sb.Append("null"); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case double x: sb.Append(Num(x)); return;
                case float f: sb.Append(Num(f)); return;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); return;
                case long n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); return;
                case string s: Q(sb, s); return;
                case List<object> a:
                {
                    bool flat = !pretty || Flat(a);
                    sb.Append('[');
                    for (int i = 0; i < a.Count; i++)
                    {
                        if (i > 0) sb.Append(flat ? ", " : ",");
                        if (!flat) Ind(sb, true, d + 1);
                        W(sb, a[i], pretty, d + 1);
                    }
                    if (!flat && a.Count > 0) Ind(sb, true, d);
                    sb.Append(']');
                    return;
                }
                case JObj o:
                {
                    bool flat = !pretty || Flat(o);
                    sb.Append('{');
                    for (int i = 0; i < o.Keys.Count; i++)
                    {
                        string k = o.Keys[i];
                        if (i > 0) sb.Append(flat ? ", " : ",");
                        if (!flat) Ind(sb, true, d + 1);
                        Q(sb, k); sb.Append(pretty ? ": " : ":");
                        W(sb, o[k], pretty, d + 1);
                    }
                    if (!flat && o.Count > 0) Ind(sb, true, d);
                    sb.Append('}');
                    return;
                }
                default: Q(sb, Convert.ToString(v, CultureInfo.InvariantCulture)); return;
            }
        }
        static void Q(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static object DeepClone(object v)
        {
            switch (v)
            {
                case JObj o:
                {
                    var c = new JObj();
                    foreach (var k in o.Keys) c[k] = DeepClone(o[k]);
                    return c;
                }
                case List<object> a:
                {
                    var c = new List<object>(a.Count);
                    foreach (var x in a) c.Add(DeepClone(x));
                    return c;
                }
                default: return v;
            }
        }
    }
}
