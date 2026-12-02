// ============================================================================
//  Plant Forge · математика: случайность, вектора, цвета, кривые
//  Перенос src/core/math.js один в один (double, тот же порядок операций),
//  чтобы одно и то же зерно давало то же растение, что и эталон на JS.
// ============================================================================
using System;
using System.Collections.Generic;
using System.Globalization;

namespace PlantForge
{
    /// <summary>Вектор из трёх double — как массив [x, y, z] в эталоне на JS.</summary>
    [Serializable]
    public struct V3
    {
        public double x, y, z;
        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public double this[int i]
        {
            get => i == 0 ? x : i == 1 ? y : z;
            set { if (i == 0) x = value; else if (i == 1) y = value; else z = value; }
        }
        public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3 operator -(V3 a) => new V3(-a.x, -a.y, -a.z);
        public static V3 operator *(V3 a, double s) => new V3(a.x * s, a.y * s, a.z * s);
        public static readonly V3 Zero = new V3(0, 0, 0);
        public static readonly V3 Up = new V3(0, 1, 0);
        public static readonly V3 Down = new V3(0, -1, 0);
        public static readonly V3 X = new V3(1, 0, 0);
        public static readonly V3 Z = new V3(0, 0, 1);
        public static readonly V3 One = new V3(1, 1, 1);
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:0.####}, {1:0.####}, {2:0.####})", x, y, z);
    }

    /// <summary>mulberry32 — детерминированный генератор (как в эталоне).</summary>
    public sealed class Rng
    {
        uint a;
        public Rng(uint seed) { a = seed; }
        public double Next()
        {
            unchecked
            {
                a += 0x6D2B79F5u;
                uint t = (a ^ (a >> 15)) * (1u | a);
                t = (t + ((t ^ (t >> 7)) * (61u | t))) ^ t;
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public double Range(double lo, double hi) => lo + (hi - lo) * Next();
        public int Int(int lo, int hi) => lo + (int)Math.Floor(Next() * (hi - lo + 1));
        public double Signed() => Next() * 2 - 1;
        public bool Chance(double p) => Next() < p;
    }

    public static class Hash
    {
        /// <summary>Первое число mulberry32(seed) — так эталон разбрасывает параметры.</summary>
        public static double First(uint seed) => new Rng(seed).Next();
        /// <summary>FNV-1a по UTF-16 символам строки.</summary>
        public static uint Str(string s)
        {
            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; }
                return h;
            }
        }
        /// <summary>Смешивание двух чисел в новое зерно.</summary>
        public static uint Mix(uint a, uint b)
        {
            unchecked
            {
                uint h = a ^ 0x9e3779b9u;
                h = (h ^ b) * 0x85ebca6bu;
                h ^= h >> 13; h *= 0xc2b2ae35u; h ^= h >> 16;
                return h;
            }
        }
    }

    public static class M
    {
        public const double TAU = Math.PI * 2;
        public const double DEG = Math.PI / 180;

        // ---------- вектора ----------
        public static V3 Madd(V3 a, V3 b, double s) => new V3(a.x + b.x * s, a.y + b.y * s, a.z + b.z * s);
        public static double Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static V3 Cross(V3 a, V3 b) => new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static double Len(V3 a) => Math.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
        public static V3 Norm(V3 a) => Norm(a, V3.Up);
        public static V3 Norm(V3 a, V3 fb)
        {
            double l = Len(a);
            return l > 1e-9 ? new V3(a.x / l, a.y / l, a.z / l) : fb;
        }
        /// <summary>Любой единичный вектор, перпендикулярный v.</summary>
        public static V3 Perp(V3 v) => Norm(Cross(Math.Abs(v.y) < 0.9 ? V3.Up : V3.X, v));
        /// <summary>Поворот v вокруг единичной оси k на угол ang (Родриг).</summary>
        public static V3 Rot(V3 v, V3 k, double ang)
        {
            double c = Math.Cos(ang), s = Math.Sin(ang);
            V3 kv = Cross(k, v);
            double kd = Dot(k, v) * (1 - c);
            return new V3(v.x * c + kv.x * s + k.x * kd, v.y * c + kv.y * s + k.y * kd, v.z * c + kv.z * s + k.z * kd);
        }
        public static V3 TurnToward(V3 d, V3 target, double t)
        {
            double c = Math.Max(-1, Math.Min(1, Dot(d, target)));
            double ang = Math.Acos(c);
            if (ang < 1e-5) return d;
            V3 axis = Norm(Cross(d, target), Perp(d));
            return Rot(d, axis, ang * t);
        }
        public static V3 AzDir(V3 n, V3 b, double az) => Norm(n * Math.Cos(az) + b * Math.Sin(az));
        public static void Hermite(V3 a, V3 ta, V3 b, V3 tb, double t, out V3 p, out V3 tan)
        {
            double t2 = t * t, t3 = t2 * t;
            double h00 = 2 * t3 - 3 * t2 + 1, h10 = t3 - 2 * t2 + t, h01 = -2 * t3 + 3 * t2, h11 = t3 - t2;
            double g00 = 6 * t2 - 6 * t, g10 = 3 * t2 - 4 * t + 1, g01 = -6 * t2 + 6 * t, g11 = 3 * t2 - 2 * t;
            p = new V3(a.x * h00 + ta.x * h10 + b.x * h01 + tb.x * h11,
                a.y * h00 + ta.y * h10 + b.y * h01 + tb.y * h11,
                a.z * h00 + ta.z * h10 + b.z * h01 + tb.z * h11);
            tan = new V3(a.x * g00 + ta.x * g10 + b.x * g01 + tb.x * g11,
                a.y * g00 + ta.y * g10 + b.y * g01 + tb.y * g11,
                a.z * g00 + ta.z * g10 + b.z * g01 + tb.z * g11);
        }
        public static double AngleBetween(V3 a, V3 b) => Math.Acos(Math.Max(-1, Math.Min(1, Dot(a, b))));
        public static V3 TurnBy(V3 d, V3 target, double ang)
        {
            double full = AngleBetween(d, target);
            if (full < 1e-5 || ang <= 0) return d;
            V3 axis = Norm(Cross(d, target), Perp(d));
            return Rot(d, axis, Math.Min(ang, full));
        }
        public static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);

        // ---------- цвет ----------
        public static V3 HexToRgb(string h)
        {
            int n = 0;
            if (!string.IsNullOrEmpty(h))
            {
                string s = h.Replace("#", "");
                if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) n = 0;
            }
            return new V3(((n >> 16) & 255) / 255.0, ((n >> 8) & 255) / 255.0, (n & 255) / 255.0);
        }
        public static string RgbToHex(V3 c)
        {
            int T(double x) => (int)Math.Max(0, Math.Min(255, JsRound(x * 255)));
            return "#" + T(c.x).ToString("x2") + T(c.y).ToString("x2") + T(c.z).ToString("x2");
        }
        static double Lin(double x) => x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        public static V3 SrgbToLinear(V3 c) => new V3(Lin(c.x), Lin(c.y), Lin(c.z));
        public static V3 MixC(V3 a, V3 b, double t) => new V3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        public static V3 ScaleC(V3 a, double s) => new V3(a.x * s, a.y * s, a.z * s);

        // ---------- плавность ----------
        public static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        public static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
        public static double Smooth(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        /// <summary>Доля роста органа: 0 до рождения, плавно до 1 за время dur.</summary>
        public static double Grow(double age, double birth, double dur) => dur <= 0 ? (age >= birth ? 1 : 0) : Smooth((age - birth) / dur);
        public static double SmoothStep(double a, double b, double x) { double t = Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        public static double Frac(double x) => x - Math.Floor(x);
        /// <summary>Math.round из JS: половинки — вверх (в C# по умолчанию — к чётному).</summary>
        public static double JsRound(double x) => Math.Floor(x + 0.5);

        // ---------- кривые ----------
        /// <summary>Кривая — точки [x, y], x по возрастанию в 0..1; между точками — Катмулл–Ром по y.</summary>
        public static double EvalCurve(List<double[]> pts, double x)
        {
            if (pts == null || pts.Count == 0) return 1;
            x = Clamp01(x);
            if (x <= pts[0][0]) return pts[0][1];
            for (int i = 0; i < pts.Count - 1; i++)
            {
                double[] a = pts[i], b = pts[i + 1];
                if (x <= b[0])
                {
                    double t = (x - a[0]) / Math.Max(1e-6, b[0] - a[0]);
                    double p0 = pts[Math.Max(0, i - 1)][1], p3 = pts[Math.Min(pts.Count - 1, i + 2)][1];
                    double t2 = t * t, t3 = t2 * t;
                    return 0.5 * ((2 * a[1]) + (-p0 + b[1]) * t + (2 * p0 - 5 * a[1] + 4 * b[1] - p3) * t2 + (-p0 + 3 * a[1] - 3 * b[1] + p3) * t3);
                }
            }
            return pts[pts.Count - 1][1];
        }
    }
}
