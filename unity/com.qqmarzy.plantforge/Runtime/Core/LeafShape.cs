// Plant Forge · форма листа 0.7 в ядре: та же формула контура, что в шейдере (PlantForgeLeaf.hlsl),
// упаковка параметров для шейдера и охват — сколько пластины строить вдоль и поперёк.
//
// Лист — гладкое объединение лопастей: центральная (с ушками она начинается позади черешка), боковые
// пальчатые лопасти и острые ушки; выемка у черешка вырезается клином. Вырезы, отверстия, жилки и зубчики
// рисует шейдер — здесь они не нужны: охват считается по контуру без них (с ними лист только меньше).
using System;
using System.Collections.Generic;

namespace PlantForge
{
    public sealed class LeafShape
    {
        // контур центральной лопасти
        public double A, B, acumen, asp;
        // основание: ушки, их форма и разворот, выемка у черешка
        public double heart, hShape, hAng, sinus;
        // пальчатые лопасти
        public int palm; public double spread, pDepth, pLen;

        const double K = 0.05;

        static double Smooth01(double a, double b, double x) { double t = M.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        static double CoreS(double u, double A, double B, double acu)
        {
            if (u <= 0 || u >= 1) return 0;
            double s = Math.Pow(Math.Max(0, Math.Sin(Math.PI * Math.Pow(u, A))), B);
            if (acu > 0) s *= 1 - acu * 0.82 * Smooth01(0.5, 0.93, u);
            return s;
        }
        static double LobeD(double px, double py, double c, double s, double ln, double asp, double A, double B, double acu, double off)
        {
            px += off;
            double x = (px * c + py * s) / ln, y = (-px * s + py * c) / ln;
            if (x > 0 && x < 1) return (CoreS(x, A, B, acu) * asp - Math.Abs(y)) * ln;
            double dx = Math.Min(x, 0) + Math.Max(x - 1, 0);
            return -Math.Sqrt(dx * dx + y * y) * ln - 1e-3;
        }
        static double Smax(double a, double b, double k) { double h = Math.Max(k - Math.Abs(a - b), 0) / k; return Math.Max(a, b) + h * h * k * 0.25; }
        static double Sector(double px, double py, double R, double thW)
        {
            double r = Math.Sqrt(px * px + py * py), th = Math.Atan2(py, px);
            return Math.Min(R - r, r * Math.Sin(M.Clamp(thW - th, -Math.PI / 2, Math.PI / 2)));
        }
        static double Wedge(double px, double py, double psi)
        {
            double r = Math.Sqrt(px * px + py * py), ph = Math.PI - Math.Atan2(py, px);
            double ps = psi * (0.55 + 0.9 * r / (r + 0.15));
            return r * Math.Sin(M.Clamp(ph - ps, -Math.PI / 2, Math.PI / 2));
        }
        static double Smin(double a, double b, double k) { double h = Math.Max(k - Math.Abs(a - b), 0) / k; return Math.Min(a, b) - h * h * k * 0.25; }

        /// <summary>«Расстояние» до края в долях длины пластины (плюс — внутри). x — вдоль жилки от черешка, y ≥ 0 — поперёк.</summary>
        public double D(double px, double py)
        {
            double bb = heart * 0.45, ln0 = 1 + bb;
            double d = LobeD(px, py, 1, 0, ln0, asp / ln0, A, B, acumen, bb);
            if (palm > 0)
            {
                for (int i = 1; i <= Math.Min(palm, 4); i++)
                {
                    double f = (double)i / palm, th = spread * f, ln = M.Lerp(1, pLen, f);
                    d = Smax(d, LobeD(px, py, Math.Cos(th), Math.Sin(th), ln, asp * 0.9 / ln, A, B, acumen, 0), K);
                }
                d = Smax(d, Sector(px, py, (1 - pDepth) * 0.6 * Math.Min(1, pLen), Math.Min(spread + 0.45, Math.PI - 0.2)), K);
            }
            if (heart > 0)
            {
                double psi = sinus * 1.3;
                if (hShape > 0)
                {
                    double th = Math.PI - psi * 0.6 - hAng, ln = heart * 0.5 * (1 + 1.1 * hShape), a = 0.5 - 0.25 * hShape;
                    d = Smax(d, LobeD(px, py, Math.Cos(th), Math.Sin(th), ln, a, 0.5757, 0.7 + 0.9 * hShape, 0, 0), K * 0.6);
                }
                if (psi > 0) d = Smin(d, Wedge(px, py, psi), 0.04);
            }
            return d;
        }

        /// <summary>Простой лист: одна лопасть от черешка — форма как раньше, охват по старой формуле.</summary>
        public bool Simple => palm == 0 && heart <= 0;

        /// <summary>Наибольшая ширина листа (полуширина, в долях длины) — после Prepare точная, до — оценка.</summary>
        public double YMax
        {
            get
            {
                if (tab != null) return yMax;
                double y = asp * 1.1;
                if (palm > 0) y = Math.Max(y, Math.Max(1, pLen) * 1.05 + asp);
                if (heart > 0) y = Math.Max(y, asp * 1.1 + heart * 0.6);
                return y + 0.05;
            }
        }

        // ---------- охват листа: таблица по u, считается один раз на лист ----------
        /// <summary>Как далеко за черешок (назад) заходит лист, в долях длины (≤ 0). Есть после Prepare.</summary>
        public double u0;
        double[] tab;
        double yMax;
        const int TAB = 96, NP = 40;

        /// <summary>Ушки (u0) и таблица охвата по контурам лопастей: каждая лопасть — две ломаные по краю,
        /// столбец таблицы берёт наибольшую |y| отрезков над ним. Объединение со сглаживанием и чутьё сглаживания
        /// края покрывает запас 0.03 (проверено на 50 формах против перебора D()); выемка только вырезает — её не учитываем.</summary>
        public LeafShape Prepare()
        {
            double bb = heart * 0.45, ln0 = 1 + bb;
            var lines = new List<double[]>();                  // ломаная: x0, y0, x1, y1, …
            void Lobe(double c, double s, double ln, double aspL, double a, double b, double acu, double off)
            {
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    var q = new double[(NP + 1) * 2];
                    for (int i = 0; i <= NP; i++)
                    {
                        double xl = (double)i / NP, X = xl * ln, Y = sg * CoreS(xl, a, b, acu) * aspL * ln;
                        q[i * 2] = X * c - Y * s - off; q[i * 2 + 1] = Math.Abs(X * s + Y * c);
                    }
                    lines.Add(q);
                }
            }
            Lobe(1, 0, ln0, asp / ln0, A, B, acumen, bb);
            if (palm > 0)
            {
                for (int i = 1; i <= Math.Min(palm, 4); i++)
                {
                    double f = (double)i / palm, th = spread * f, ln = M.Lerp(1, pLen, f);
                    Lobe(Math.Cos(th), Math.Sin(th), ln, asp * 0.9 / ln, A, B, acumen, 0);
                }
                double R = (1 - pDepth) * 0.6 * Math.Min(1, pLen), thW = Math.Min(spread + 0.45, Math.PI - 0.2);
                var q = new double[(16 + 3) * 2];               // перепонка: от черешка по дуге и обратно
                for (int j = 0; j <= 16; j++) { q[(j + 1) * 2] = R * Math.Cos(thW * j / 16); q[(j + 1) * 2 + 1] = Math.Abs(R * Math.Sin(thW * j / 16)); }
                lines.Add(q);                                    // первая и последняя точки — начало координат
            }
            if (heart > 0 && hShape > 0)
            {
                double psi = sinus * 1.3, th = Math.PI - psi * 0.6 - hAng;
                Lobe(Math.Cos(th), Math.Sin(th), heart * 0.5 * (1 + 1.1 * hShape), 0.5 - 0.25 * hShape, 0.5757, 0.7 + 0.9 * hShape, 0, 0);
            }
            double xmin = 0;
            foreach (var q in lines) for (int i = 0; i < q.Length; i += 2) xmin = Math.Min(xmin, q[i]);
            u0 = Simple ? 0 : Math.Min(0, xmin - 0.03);
            double span = 1 - u0;
            var t = new double[TAB + 1];
            yMax = 0;
            foreach (var q in lines)
                for (int i = 0; i + 3 < q.Length; i += 2)
                {
                    double x1 = q[i], y1 = q[i + 1], x2 = q[i + 2], y2 = q[i + 3], y = Math.Max(y1, y2);
                    int i0 = Math.Max(0, (int)Math.Floor((Math.Min(x1, x2) - u0) / span * TAB));
                    int i1 = Math.Min(TAB, (int)Math.Ceiling((Math.Max(x1, x2) - u0) / span * TAB));
                    for (int k = i0; k <= i1; k++) if (y > t[k]) t[k] = y;
                    if (y > yMax) yMax = y;
                }
            for (int k = 0; k <= TAB; k++) if (t[k] > 0) t[k] += 0.03;
            yMax += 0.03;
            tab = t;
            return this;
        }
        /// <summary>Наибольший охват на участке [ua, ub] (по таблице, с соседями — с запасом).</summary>
        public double CoverRange(double ua, double ub)
        {
            if (ua > ub) { double q = ua; ua = ub; ub = q; }
            double span = 1 - u0;
            int i0 = (int)Math.Floor((ua - u0) / span * TAB), i1 = (int)Math.Ceiling((ub - u0) / span * TAB);
            double m = 0;
            for (int i = Math.Max(0, i0 - 1); i <= Math.Min(TAB, i1 + 1); i++) m = Math.Max(m, tab[i]);
            return m;
        }

        // ---------- упаковка для шейдера: поля по 6 бит в одном float (24 бита мантиссы — точно) ----------
        static double Q6(double x, double lo, double hi) => Math.Round(M.Clamp01((x - lo) / (hi - lo)) * 63);

        /// <summary>sh2.x листа 0.7: выемка на кончике, число, угол и изгиб боковых жилок. Отрицательное — признак формы 0.7.</summary>
        public static double PackVeins(double notch, int veinN, double veinAngDeg, double veinCurve) =>
            -(1 + Q6(notch, 0, 1) + 64 * M.Clamp(veinN, 0, 63) + 4096 * Q6(veinAngDeg, 10, 85) + 262144 * Q6(veinCurve, 0, 1));

        /// <summary>sh2.z листа 0.7: ушки, их форма и разворот, выемка у черешка.</summary>
        public double PackBase() =>
            -(1 + Q6(heart, 0, 1) + 64 * Q6(hShape, 0, 1) + 4096 * Q6(hAng * 180 / Math.PI, 0, 100) + 262144 * Q6(sinus, 0, 1));

        /// <summary>sh3: ширина, оттянутый кончик и рельеф; пальчатые лопасти; вырезы; отверстия.</summary>
        public double[] PackSh3(double relief, int splits, double splitDepth, double splitWidth, double jitter,
                                int holes, double holeSize, double holePos, double holeLen)
        {
            double a10 = Math.Round(M.Clamp01(asp / 2) * 1023);
            return new[]
            {
                a10 + 1024 * Q6(acumen, 0, 1) + 65536 * Q6(relief, 0, 1),
                Math.Min(palm, 4) + 8 * Q6(spread * 180 / Math.PI, 15, 150) + 512 * Q6(pDepth, 0, 1) + 32768 * Q6(pLen, 0.2, 1.2),
                M.Clamp(splits, 0, 31) + 32 * Q6(splitDepth, 0, 1) + 2048 * Q6(splitWidth, 0, 1) + 131072 * Q6(jitter, 0, 1),
                M.Clamp(holes, 0, 31) + 32 * Q6(holeSize, 0, 1) + 2048 * Q6(holePos, 0, 1) + 131072 * Q6(holeLen, 0, 1),
            };
        }

        /// <summary>Ширина так, как её увидит шейдер (10 бит) — охват считается по ней же.</summary>
        public static double QuantAsp(double asp) => Math.Round(M.Clamp01(asp / 2) * 1023) / 1023 * 2;
        /// <summary>Значения так, как их увидит шейдер (6 бит).</summary>
        public static double Quant(double x, double lo, double hi) => lo + Q6(x, lo, hi) / 63 * (hi - lo);
    }
}
