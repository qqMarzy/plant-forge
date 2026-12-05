// Plant Forge · что есть у растения в данном возрасте (для внешнего кода): бутоны, раскрытые цветки, плоды.
// Обход дерева органов по тем же правилам появления, что и у сборщика (Build.cs: BuildAxis / BuildFlower):
// ось есть, если возраст больше её рождения; орган на оси — если его сегмент уже начал расти и возраст больше
// рождения органа. От уровня детализации и камеры ответ не зависит (те решают только, ЧЕМ рисовать орган).
using System;

namespace PlantForge
{
    /// <summary>Сводка развития экземпляра растения в данном возрасте. Считается по виду, зерну и возрасту —
    /// не по мешу, поэтому одинакова на любом уровне детализации и не ждёт пересборки.</summary>
    [Serializable]
    public struct PlantDevelopment
    {
        /// <summary>Доля основного периода роста, 0…1.</summary>
        public float growth;
        /// <summary>Возраст, дни роста.</summary>
        public double ageDays;
        /// <summary>Длительность основного периода роста, дни (с этого возраста растение взрослое).</summary>
        public double durationDays;
        /// <summary>Бутоны: цветок появился, но ещё не начал раскрываться.</summary>
        public int buds;
        /// <summary>Раскрывающиеся и раскрытые цветки (лепестки видны, не увяли).</summary>
        public int flowers;
        /// <summary>Отцветшие цветки (лепестки опали).</summary>
        public int withered;
        /// <summary>Завязавшиеся плоды (любой зрелости).</summary>
        public int fruits;
        /// <summary>Созревшие плоды (цвет зрелости достигнут).</summary>
        public int ripeFruits;

        public bool IsFullyGrown => growth >= 1f;
        public bool HasFlowers => flowers > 0;
        public bool HasFruits => fruits > 0;
        public bool HasRipeFruits => ripeFruits > 0;

        public override string ToString() =>
            $"рост {growth:0.###} ({ageDays:0.##} из {durationDays:0.##} дн), бутонов {buds}, цветков {flowers}, отцвело {withered}, плодов {fruits} (зрелых {ripeFruits})";
    }

    public static class Development
    {
        /// <summary>Порог «раскрылся» и «созрел» по доле стадии (как цвет и форма в сборщике переходят плавно).</summary>
        const double OpenAt = 0.05, RipeAt = 0.98;

        /// <summary>Посчитать бутоны, цветки и плоды экземпляра в возрасте age (дни).</summary>
        public static PlantDevelopment Census(PlantInstance inst, double age)
        {
            var d = new PlantDevelopment();
            if (inst == null) return d;
            d.durationDays = inst.days;
            d.ageDays = age;
            d.growth = inst.days > 0 ? (float)Math.Max(0, Math.Min(1, age / inst.days)) : 1f;
            if (inst.root != null) Axis(inst.root, age, ref d);
            return d;
        }

        static void Axis(AxisOrgan o, double age, ref PlantDevelopment d)
        {
            if (age <= o.birth) return;                                   // как BuildAxis
            int m = 0;
            for (int i = 0; i < o.n; i++) if (age > o.segs[i].birth) m = i + 1;
            if (m == 0 || o.kids == null) return;
            foreach (var kd in o.kids)
            {
                if (kd.seg >= m || age <= kd.o.birth) continue;          // как цикл детей в BuildAxis
                switch (kd.o)
                {
                    case AxisOrgan a: Axis(a, age, ref d); break;
                    case FlowerOrgan f: Flower(f, age, ref d); break;
                    case FruitOrgan fr: Fruit(fr, age, ref d); break;
                }
            }
        }

        static void Flower(FlowerOrgan o, double age, ref PlantDevelopment d)
        {
            double bud = M.Grow(age, o.birth, o.budDur);
            if (bud <= 0) return;                                         // как BuildFlower
            double op = M.Grow(age, o.openStart, o.openDur);
            double wi = !double.IsInfinity(o.witherStart) ? M.Grow(age, o.witherStart, o.witherDur) : 0;
            if (wi >= 1) d.withered++;
            else if (op > OpenAt) d.flowers++;
            else d.buds++;
            if (o.kids == null) return;
            foreach (var kd in o.kids)                                   // плоды цветка (KidsFruit)
                if (kd.o is FruitOrgan fr && age > kd.o.birth) Fruit(fr, age, ref d);
        }

        static void Fruit(FruitOrgan o, double age, ref PlantDevelopment d)
        {
            if (M.Grow(age, o.birth, o.dur) <= 0) return;
            d.fruits++;
            if (M.Grow(age, o.ripenStart, o.ripenDur) >= RipeAt) d.ripeFruits++;
        }
    }
}
