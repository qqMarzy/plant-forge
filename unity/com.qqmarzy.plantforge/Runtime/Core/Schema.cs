// ============================================================================
//  Plant Forge · схема вида растения (перенос src/core/schema.js)
//
//  Вид — дерево ЧАСТЕЙ. Частей пять: ось, лист, цветок, плод, колючки.
//  Значение параметра — число / строка / bool или объект
//    { "v": 1.2, "var": 0.1, "curve": [[0,0.6],[0.5,1],[1,0.4]] }
//  v — база, var — разброс (у каждого органа свой), curve — множитель по
//  положению на родителе. Эта таблица — единственный источник правды и для
//  ядра, и для окна-конструктора (подписи, диапазоны, подсказки).
// ============================================================================
using System;
using System.Collections.Generic;
using System.Linq;

namespace PlantForge
{
    public sealed class ParamDef
    {
        public string key, label, group, type;   // number | int | angle | color | enum | bool | curve
        public double min, max, step;
        public object def;
        public string unit = "", hint;
        public bool vary, curve;
        public string[][] options;                // для enum: [значение, подпись]
        public Func<Func<string, object>, bool> show;   // показывать ли при таких базовых значениях
        /// <summary>Логарифмическая шкала (размеры от миллиметров до метров): разброс — в долях значения.</summary>
        public bool IsRelative => min > 0 && max / min >= 40;
    }

    public sealed class TypeDef
    {
        public string id, label, icon, about;
        public string[] children;
        public JObj defaultPlace;
        public List<ParamDef> prms;
    }

    public sealed class GroupDef { public string id, label; }

    /// <summary>Часть вида: тип, имя, параметры и вложенные части.</summary>
    public sealed class Part
    {
        public string id, type, name;
        public JObj prms = new JObj();
        public List<Part> children = new List<Part>();

        public static Part FromJson(JObj j)
        {
            var p = new Part
            {
                id = j.Get("id") as string ?? Schema.NewId("p"),
                type = j.Get("type") as string ?? "axis",
                name = j.Get("name") as string ?? "",
                prms = j.Get("params") is JObj pj ? pj.Clone() : new JObj(),
            };
            if (j.Get("children") is List<object> ch)
                foreach (var c in ch) if (c is JObj cj) p.children.Add(FromJson(cj));
            return p;
        }
        public JObj ToJson()
        {
            var j = new JObj();
            j["id"] = id; j["type"] = type; j["name"] = name;
            j["params"] = prms.Clone();
            j["children"] = children.Select(c => (object)c.ToJson()).ToList();
            return j;
        }
        public Part DeepClone() => FromJson(ToJson());
    }

    /// <summary>Вид растения — рецепт, из которого растёт сколько угодно разных растений.</summary>
    public sealed class Species
    {
        public string format = Schema.FORMAT, id = "", name = "Новый вид", about = "";
        public Part root;

        public static Species FromJson(string text)
        {
            if (!(Json.Parse(text) is JObj j)) throw new FormatException("Файл вида: ожидался объект JSON");
            return FromJson(j);
        }
        public static Species FromJson(JObj j)
        {
            if (!(j.Get("root") is JObj r)) throw new FormatException("Файл вида: нет корневой части (root)");
            var s = new Species
            {
                format = j.Get("format") as string ?? Schema.FORMAT,
                id = j.Get("id") as string ?? "",
                name = j.Get("name") as string ?? "Без имени",
                about = j.Get("about") as string ?? "",
                root = Part.FromJson(r),
            };
            Schema.Validate(s);
            return s;
        }
        public JObj ToJson()
        {
            var j = new JObj();
            j["format"] = Schema.FORMAT;
            if (!string.IsNullOrEmpty(id)) j["id"] = id;
            j["name"] = name;
            if (!string.IsNullOrEmpty(about)) j["about"] = about;
            j["root"] = root.ToJson();
            return j;
        }
        public string ToJsonText(bool pretty = true) => Json.Write(ToJson(), pretty);
        public Species DeepClone() => FromJson(ToJson());
    }

    public static class Schema
    {
        public const string FORMAT = "plant-forge/species@1";

        public static readonly GroupDef[] Groups =
        {
            new GroupDef { id = "place", label = "Где растёт" },
            new GroupDef { id = "form", label = "Размер и форма" },
            new GroupDef { id = "bend", label = "Изгиб" },
            new GroupDef { id = "edge", label = "Контур" },
            new GroupDef { id = "cuts", label = "Разрезы и отверстия" },
            new GroupDef { id = "veins", label = "Жилки и рельеф" },
            new GroupDef { id = "growth", label = "Рост" },
            new GroupDef { id = "color", label = "Цвет" },
            new GroupDef { id = "surface", label = "Поверхность" },
            new GroupDef { id = "life", label = "Живость" },
        };

        // ---------- конструкторы описаний ----------
        static ParamDef Num(string key, string label, string group, double min, double max, double step, double def, string unit = "", bool vary = false, bool curve = false, string hint = null) =>
            new ParamDef { key = key, label = label, group = group, type = "number", min = min, max = max, step = step, def = def, unit = unit, vary = vary, curve = curve, hint = hint };
        static ParamDef Int(string key, string label, string group, double min, double max, double def, string hint = null, bool vary = false, bool curve = false) =>
            new ParamDef { key = key, label = label, group = group, type = "int", min = min, max = max, step = 1, def = def, hint = hint, vary = vary, curve = curve };
        static ParamDef Ang(string key, string label, string group, double min, double max, double step, double def, bool vary = false, bool curve = false, string hint = null) =>
            new ParamDef { key = key, label = label, group = group, type = "angle", min = min, max = max, step = step, def = def, unit = "°", vary = vary, curve = curve, hint = hint };
        static ParamDef Col(string key, string label, string def, string hint = null) =>
            new ParamDef { key = key, label = label, group = "color", type = "color", def = def, hint = hint };
        static ParamDef Bool(string key, string label, string group, bool def, string hint = null) =>
            new ParamDef { key = key, label = label, group = group, type = "bool", def = def, hint = hint };
        // поверхность органа: свет и цвет без текстур и шума — для любой части
        static ParamDef[] Surface(double gloss, string glossHint, bool shade)
        {
            var l = new List<ParamDef>
            {
                Num("gloss", "Блеск", "surface", 0, 1, 0.01, gloss, hint: glossHint),
                Num("sharp", "Чёткость блика", "surface", 0, 1, 0.01, 0.5, hint: "Мало — широкий мягкий отсвет (матовая, сатиновая поверхность), много — маленький яркий блик (гладкий плод, восковой лист)").Show(WhenPositive("gloss")),
                Num("soft", "Мягкость", "surface", 0, 1, 0.01, 0, hint: "Свет рассеивается внутри: тонкий лист сильнее светится насквозь, плод и мясистый лист мягче переходят в тень и сочнее по цвету у её границы"),
                Num("sheen", "Бархат", "surface", 0, 1, 0.01, 0, hint: "Мягкий светлый край, как у опушённого стебля или листа и у сизого налёта суккулента"),
                Num("colorVar", "Разброс цвета", "surface", 0, 1, 0.01, 0, hint: "У каждого органа свой оттенок и светлота — без пятен и шума. Плоды, листья, лепестки перестают быть одинаковыми"),
            };
            if (shade) l.Add(Num("shade", "Тень внутри кроны", "surface", 0, 1, 0.01, 0, hint: "Чем глубже в кроне, ближе к оси и ниже — тем темнее; снаружи и сверху — светлее. Объём без полигонов"));
            return l.ToArray();
        }

        static Func<Func<string, object>, bool> WhenAttach(params string[] modes) => p => Array.IndexOf(modes, p("attach") as string) >= 0;
        static Func<Func<string, object>, bool> WhenPositive(string key) => p => AsNum(p(key)) > 0;
        static Func<Func<string, object>, bool> WhenAnyPositive(params string[] keys) => p => keys.Any(k => AsNum(p(k)) > 0);
        static Func<Func<string, object>, bool> WhenAllPositive(params string[] keys) => p => keys.All(k => AsNum(p(k)) > 0);
        static ParamDef Show(this ParamDef d, Func<Func<string, object>, bool> f) { d.show = f; return d; }

        // ---------- расположение (для всех частей, кроме корневой) ----------
        public static readonly List<ParamDef> Placement = new List<ParamDef>
        {
            new ParamDef { key = "attach", label = "Где на родителе", group = "place", type = "enum", def = "nodes",
                options = new[] { new[] { "nodes", "В узлах" }, new[] { "along", "Вдоль" }, new[] { "tip", "На верхушке" }, new[] { "base", "У основания" }, new[] { "center", "В центре цветка" } },
                hint = "В узлах — как листья на стебле. Вдоль — равномерно по длине. На верхушке — цветок, зонтик. У основания — пучок, как у травы." },
            Num("from", "От", "place", 0, 1, 0.01, 0, hint: "Начало участка на родителе: 0 — низ, 1 — верх").Show(WhenAttach("nodes", "along")),
            Num("to", "До", "place", 0, 1, 0.01, 1, hint: "Конец участка на родителе").Show(WhenAttach("nodes", "along")),
            Int("perNode", "Сколько в узле", "place", 1, 8, 1, "1 — по одному, 2 — супротивно, 3 и больше — мутовка").Show(WhenAttach("nodes")),
            Int("count", "Количество", "place", 1, 80, 5).Show(WhenAttach("along", "tip", "base", "center")),
            Bool("onRibs", "По рёбрам родителя", "place", false, "Для кактуса: количество — на каждое ребро").Show(WhenAttach("along")),
            Bool("randomTurn", "Случайный начальный поворот", "place", true, "Выключи, чтобы задать поворот вручную — например, чтобы листочки сложного листа лежали в одной плоскости"),
            Ang("phase", "Начальный поворот", "place", 0, 360, 1, 90).Show(p => p("randomTurn") is bool b && !b),
            Ang("turn", "Поворот между соседними", "place", 0, 180, 0.5, 137.5, hint: "137.5° — спираль, 180° — поочерёдно, 90° — накрест").Show(WhenAttach("nodes", "along", "base")),
            Ang("angle", "Угол от родителя", "place", 0, 180, 1, 55, vary: true, curve: true, hint: "0° — вдоль родителя, 90° — в сторону, больше 90° — вниз"),
            Ang("jitter", "Неровность по кругу", "place", 0, 90, 1, 12),
            Num("skip", "Пропуски", "place", 0, 0.9, 0.01, 0, hint: "Вероятность, что орган на своём месте не вырастет"),
            Num("stagger", "Задержка между соседними", "place", 0, 10, 0.05, 0.3, "дн", hint: "Соседние органы появляются не одновременно, а по очереди").Show(WhenAttach("tip", "base", "along", "center")),
        };

        static JObj Obj(params object[] kv)
        {
            var o = new JObj();
            for (int i = 0; i + 1 < kv.Length; i += 2) o[(string)kv[i]] = kv[i + 1] is int n ? (double)n : kv[i + 1];
            return o;
        }

        // ---------- типы частей ----------
        public static readonly Dictionary<string, TypeDef> Types = new Dictionary<string, TypeDef>
        {
            ["axis"] = new TypeDef
            {
                id = "axis", label = "Ось", icon = "axis",
                about = "Стебель, ветка, ствол, черешок сложного листа или тело кактуса",
                children = new[] { "axis", "leaf", "flower", "fruit", "spines" },
                defaultPlace = Obj("attach", "along", "from", 0.45, "to", 0.9, "count", 3, "angle", 45, "turn", 137.5),
                prms = new List<ParamDef>
                {
                    Num("length", "Длина", "form", 0.005, 8, 0.005, 1.5, "м", true, true),
                    Int("internodes", "Междоузлий", "form", 1, 40, 8, "На сколько отрезков делится ось. Листья «в узлах» сидят на их стыках"),
                    Num("spacing", "Узлы гуще у основания", "form", -1, 2.5, 0.05, 0.6, hint: "0 — равномерно; больше — внизу короткие междоузлия (розетка), меньше — наоборот"),
                    Num("thickness", "Толщина", "form", 0.001, 0.8, 0.001, 0.05, "м", true, true),
                    Num("tip", "Толщина у верхушки", "form", 0, 1.5, 0.01, 0.38, hint: "Доля от толщины у основания"),
                    new ParamDef { key = "profile", label = "Профиль толщины", group = "form", type = "curve", def = null, hint = "Как меняется толщина по длине самой оси — бочонок, бутылка, конус" },
                    Int("ribs", "Рёбра", "form", 0, 32, 0, "0 — круглое сечение, как у стебля; 8–20 — кактус"),
                    Num("ribDepth", "Глубина рёбер", "form", 0, 0.6, 0.01, 0.15),
                    Num("cap", "Округлость верхушки", "form", 0, 1.5, 0.01, 0.3),
                    Num("point", "Заострённая верхушка", "form", 0, 1, 0.01, 0.6, hint: "Кончик оси, на котором ничего не растёт, сужается в почку, а не обрывается срезом"),
                    Num("flare", "Расширение у основания", "form", 0, 1.5, 0.01, 0),
                    Num("swell", "Утолщения в узлах", "form", 0, 0.6, 0.01, 0.15),
                    Num("pipe", "Толщина от веток", "form", 0, 1, 0.01, 0, hint: "Правило да Винчи: ниже каждой ветки ось толще ровно на неё. Ствол сам утолщается вместе с кроной, а ветка никогда не толще ствола"),

                    Ang("curvature", "Изгиб", "bend", 0, 180, 1, 15, vary: true),
                    Num("gravity", "Тянется вверх / свисает", "bend", -1, 1, 0.01, 0, vary: true, hint: "Плюс — выпрямляется к свету, минус — свисает под своим весом"),
                    Ang("wobble", "Извилистость", "bend", 0, 40, 0.5, 4),
                    Ang("nod", "Поникание молодой верхушки", "bend", 0, 60, 1, 12, hint: "Пока растёт, кончик клонится, потом выпрямляется — это и даёт «живость»"),
                    Num("climb", "Цепкость", "bend", 0, 1, 0.01, 0, hint: "Лазает по опорам: у стены ось ложится на неё и ползёт вдоль, вверх тянет светолюбие. Без опоры лазающее растение не держит себя и стелется"),
                    Num("sag", "Прогиб под плодами", "bend", 0, 1, 0.01, 0, hint: "Ось клонится под весом своих плодов: чем они тяжелее, а ось тоньше, тем сильнее. Плоды ещё маленькие — ось прямая"),
                    Ang("coil", "Завиток на конце", "bend", 0, 720, 5, 0, hint: "Кончик закручивается улиткой: усики, молодой папоротник"),
                    Ang("helix", "Закрутка спиралью", "bend", 0, 1440, 5, 0, hint: "Плоскость изгиба поворачивается вдоль оси — изгиб и завиток становятся пружиной"),
                    Num("smoothJoin", "Плавное отхождение", "bend", 0, 1, 0.01, 0.4, hint: "Ветка выходит из родителя по дуге, вдоль него, а не под углом сразу — стык без излома"),

                    Num("delay", "Задержка появления", "growth", 0, 60, 0.05, 0.2, "дн", true, true),
                    Num("duration", "Время роста", "growth", 0.1, 90, 0.1, 4, "дн", true, true),

                    Col("colorBase", "Цвет у основания", "#857f5e"),
                    Col("color", "Основной цвет", "#8f9c6c"),
                    Col("colorYoung", "Молодой побег", "#a9b872"),
                    Num("bark", "Кора", "color", 0, 1, 0.01, 0, hint: "Трещины коры рисует шейдер — полигонов не добавляет"),
                }.Concat(Surface(0, "Глянец кожицы: у стебля обычно ноль, у кактуса и мясистых побегов — немного", true)).Concat(new[]
                {
                    Num("sway", "Гибкость на ветру", "life", 0, 1, 0.01, 0.5),
                }).ToList(),
            },
            ["leaf"] = new TypeDef
            {
                id = "leaf", label = "Лист", icon = "leaf",
                about = "Лист, травинка, мясистый лист суккулента",
                children = new string[0],
                defaultPlace = Obj("attach", "nodes", "perNode", 1, "angle", 55, "turn", 137.5, "from", 0.05, "to", 0.95),
                prms = new List<ParamDef>
                {
                    Num("length", "Длина", "form", 0.005, 2.5, 0.005, 0.6, "м", true, true),
                    Num("width", "Ширина", "form", 0.01, 1.5, 0.01, 0.4, vary: true, curve: true, hint: "Доля от длины"),
                    Num("widest", "Где шире всего", "form", 0.15, 0.85, 0.01, 0.4, hint: "Ближе к 0 — у основания, ближе к 1 — у кончика"),
                    Num("pointy", "Заострённость", "form", 0, 1, 0.01, 0.45),
                    Num("petiole", "Черешок", "form", 0, 0.6, 0.01, 0.12, hint: "Доля длины"),
                    Num("petioleWidth", "Толщина черешка", "form", 0.001, 0.06, 0.001, 0.014, "м"),
                    Num("thickness", "Мясистость", "form", 0, 0.5, 0.005, 0.03, hint: "Толщина пластины: 0.03 — обычный лист, 0.2 и больше — суккулент"),

                    Num("fold", "Сгиб по жилке", "bend", 0, 1, 0.01, 0.14),
                    Ang("droop", "Провисание", "bend", -60, 180, 1, 35, vary: true, curve: true),
                    Num("curl", "Загиб краёв", "bend", -1, 1, 0.01, 0.05),
                    Num("wave", "Волнистость края", "bend", 0, 1, 0.01, 0.1, hint: "Крупная волна — геометрией вблизи, мелкая рябь — шейдером"),
                    Ang("petioleBend", "Изгиб черешка", "bend", -90, 150, 1, 0, vary: true, curve: true, hint: "Черешок дугой: плюс — выгибается наружу и вниз, как под весом пластины; минус — вверх"),
                    Ang("bladeAngle", "Наклон пластины", "bend", -90, 150, 1, 0, vary: true, curve: true, hint: "Излом между черешком и пластиной: плюс — пластина опускается (монстера, антуриум), 90° — лежит поперёк черешка (кувшинка, настурция)"),

                    Int("cluster", "Листьев на карточке", "form", 1, 15, 1, "Больше 1 — веточка-карточка: шейдер рисует на ней столько листочков (форма, зубчики, жилки — от этого листа), а полигонов как у одного листа. Длина и ширина — всей веточки"),
                    Int("teeth", "Зубчики по краю", "edge", 0, 60, 0, "Контур рисует шейдер: сколько угодно зубчиков, лопастей и выемок — ни одного лишнего полигона"),
                    Num("teethDepth", "Глубина зубчиков", "edge", 0.01, 0.99, 0.01, 0.3).Show(WhenPositive("teeth")),
                    Int("lobes", "Лопасти", "edge", 0, 9, 0, "Глубокие выемки по краю, как у дуба"),
                    Num("lobeDepth", "Глубина лопастей", "edge", 0.01, 0.95, 0.01, 0.4).Show(WhenPositive("lobes")),
                    Num("notch", "Выемка на кончике", "edge", 0, 1, 0.01, 0),
                    Num("acumen", "Оттянутый кончик", "edge", 0, 1, 0.01, 0, vary: true, hint: "Кончик вытянут в узкий хвостик — как у фикуса священного и многих тропических листьев"),
                    Num("heart", "Ушки у основания", "edge", 0, 1, 0.01, 0, vary: true, curve: true, hint: "Пластина заходит за черешок двумя лопастями — сердцевидный лист. Черешок прикреплён в выемке между ушками"),
                    Num("heartShape", "Острые ушки", "edge", 0, 1, 0.01, 0, hint: "0 — округлые (сердцевидный лист), 1 — длинные острые: стреловидный лист (алоказия, стрелолист)").Show(WhenPositive("heart")),
                    Ang("heartAngle", "Ушки врозь", "edge", 0, 100, 1, 20, hint: "0° — острые ушки смотрят назад, 90° — в стороны (копьевидный лист)").Show(WhenAllPositive("heart", "heartShape")),
                    Num("sinus", "Выемка у черешка", "edge", 0, 1, 0.01, 0.3, hint: "Насколько раскрыта выемка между ушками. 0 — ушки сомкнуты и черешок приходится на середину пластины (щитовидный лист — кувшинка, настурция: поставь «Наклон пластины» около 90°)").Show(WhenPositive("heart")),
                    Int("palm", "Пальчатые лопасти", "edge", 0, 4, 0, "Пары боковых лопастей веером от черешка: 1 — трёхлопастный лист (плющ, инжир), 2 — пятилопастный (клён), больше — веер"),
                    Ang("palmSpread", "Раскрытие лопастей", "edge", 15, 150, 1, 60, hint: "Угол крайних лопастей от средней").Show(WhenPositive("palm")),
                    Num("palmDepth", "Глубина между лопастями", "edge", 0, 1, 0.01, 0.5, vary: true, hint: "0 — лопасти едва намечены, 1 — лист рассечён до черешка").Show(WhenPositive("palm")),
                    Num("palmLen", "Длина боковых лопастей", "edge", 0.2, 1.2, 0.01, 0.8, hint: "Крайние лопасти в долях средней").Show(WhenPositive("palm")),

                    Int("splits", "Разрезы", "cuts", 0, 30, 0, "С каждой стороны: разрезы от края к средней жилке вдоль боковых жилок — монстера, филодендрон. С кривой ∿ — у нижних листьев меньше", true, true),
                    Num("splitDepth", "Глубина разрезов", "cuts", 0, 1, 0.01, 0.6, vary: true, curve: true, hint: "Доля пути от края к средней жилке").Show(WhenPositive("splits")),
                    Num("splitWidth", "Ширина разрезов", "cuts", 0, 1, 0.01, 0.4, hint: "У края разрез шире, к жилке сужается").Show(WhenPositive("splits")),
                    Int("holes", "Отверстия", "cuts", 0, 30, 0, "С каждой стороны: отверстия между боковыми жилками — монстера, монстера Адансона. При том же числе, что разрезов, лежат на их продолжении", true, true),
                    Num("holeSize", "Размер отверстий", "cuts", 0, 1, 0.01, 0.5, vary: true, curve: true).Show(WhenPositive("holes")),
                    Num("holePos", "Отверстия от жилки", "cuts", 0, 1, 0.01, 0.35, hint: "0 — у средней жилки, 1 — у края").Show(WhenPositive("holes")),
                    Num("holeLen", "Вытянутость отверстий", "cuts", 0, 1, 0.01, 0.5, hint: "Вдоль боковых жилок: 0 — круглые, 1 — длинные щели").Show(WhenPositive("holes")),
                    Num("cutJitter", "Неравномерность", "cuts", 0, 1, 0.01, 0.35, hint: "Разрезы разной глубины и ширины, отверстия разного размера, некоторых нет — у каждого листа по-своему").Show(WhenAnyPositive("splits", "holes")),

                    Int("veinCount", "Боковых жилок", "veins", 0, 40, 0, "С каждой стороны. 0 — сами: по разрезам, если они есть, иначе 8"),
                    Ang("veinAngle", "Угол жилок", "veins", 10, 85, 1, 50, hint: "Угол боковых жилок к средней. По ним же идут разрезы и отверстия"),
                    Num("veinCurve", "Изгиб жилок", "veins", 0, 1, 0.01, 0.3, hint: "У края жилки загибаются к кончику"),
                    Num("relief", "Рельеф", "veins", 0, 1, 0.01, 0, hint: "Пластина вздута между жилками, вдоль средней жилки — желобок. Только светом, ни одного полигона"),

                    Num("delay", "Задержка появления", "growth", 0, 30, 0.05, 0.1, "дн", true, true),
                    Num("duration", "Время роста", "growth", 0.1, 30, 0.1, 1.4, "дн", true),

                    Col("color", "Цвет", "#71845a"),
                    Col("colorLight", "Жилка и изнанка", "#aab686"),
                    Col("colorYoung", "Молодой лист", "#a9b872"),
                    Col("tipColor", "Цвет кончика", "#b06a6a"),
                    Num("tipAmount", "Сколько кончика окрашено", "color", 0, 1, 0.01, 0),
                    Num("edgeTint", "Окраска по краю", "color", 0, 1, 0.01, 0, hint: "Цвет кончика заходит на края пластины и густеет к кончику — как розовая кайма у эхеверии"),
                    Num("youth", "Молодой цвет у взрослого", "color", 0, 1, 0.01, 0, curve: true, hint: "Доля цвета «Молодой лист», которая остаётся у выросшего листа. С кривой по положению — светлые молодые листья в центре розетки или у верхушки"),
                    Num("veins", "Заметность жилок", "veins", 0, 1, 0.01, 0.5),
                }.Concat(Surface(0, "Восковой глянец пластины: у большинства листьев ноль, у толстых гладких — немного", false)).Concat(new[]
                {
                    Num("shade", "Тень внутри кроны", "surface", 0, 1, 0.01, 0, hint: "Листья в глубине кроны, у ствола и смотрящие вниз темнее, снаружи и сверху — светлее. Крона читается объёмной; стоит ноль полигонов"),

                    Num("irregular", "Неровность", "life", 0, 1, 0.01, 0.5, hint: "Скрутка, изгиб вбок и разные половинки — чтобы листья не были одинаковыми"),
                    Num("sway", "Трепет на ветру", "life", 0, 1, 0.01, 0.5),
                }).ToList(),
            },
            ["flower"] = new TypeDef
            {
                id = "flower", label = "Цветок", icon = "flower",
                about = "Бутон → цветок → увядание. Может нести плод",
                children = new[] { "fruit" },
                defaultPlace = Obj("attach", "tip", "count", 1, "angle", 0),
                prms = new List<ParamDef>
                {
                    Num("size", "Длина лепестка", "form", 0.01, 1, 0.005, 0.36, "м", true, true),
                    Int("petals", "Лепестков", "form", 2, 48, 6),
                    Int("layers", "Слоёв лепестков", "form", 1, 4, 1),
                    Num("width", "Ширина лепестка", "form", 0.04, 1.4, 0.01, 0.55, hint: "Доля от длины"),
                    Num("widest", "Где шире всего", "form", 0.2, 0.9, 0.01, 0.65),
                    Num("round", "Округлость кончика", "form", 0, 1, 0.01, 0.75),
                    Ang("open", "Раскрытие", "form", 0, 170, 1, 68, vary: true),
                    Num("cup", "Чашечка", "form", 0, 1, 0.01, 0.25),
                    Ang("curl", "Изгиб лепестка", "form", -80, 80, 1, 8, hint: "Плюс — кончики наружу, минус — внутрь"),
                    Num("ruffle", "Волнистость", "form", 0, 1, 0.01, 0.2),
                    Num("center", "Серединка", "form", 0, 0.4, 0.002, 0.06, "м"),
                    Num("centerHeight", "Выпуклость серединки", "form", 0, 2, 0.01, 0.55),
                    Int("sepals", "Чашелистики", "form", 0, 12, 5),
                    Num("sepalSize", "Размер чашелистиков", "form", 0, 1.2, 0.01, 0.42),
                    Num("tube", "Трубка цветка", "form", 0, 2, 0.01, 0, hint: "Вытянутое основание цветка, покрытое чешуйками (кактусы, фуксии). Длина — в долях размера цветка; чешуйки рисует шейдер"),
                    Num("stalk", "Цветоножка", "form", 0, 0.4, 0.001, 0, "м", hint: "Тонкий стебелёк между осью и цветком; под весом плода он изгибается"),
                    Num("notch", "Выемка на лепестке", "edge", 0, 1, 0.01, 0),
                    Num("fringe", "Бахрома", "edge", 0, 0.95, 0.01, 0, hint: "Зубчатый край, как у гвоздики"),

                    Num("delay", "Задержка появления", "growth", 0, 60, 0.05, 0.3, "дн", true, true),
                    Num("bud", "Бутон", "growth", 0.1, 30, 0.1, 1.2, "дн", true),
                    Num("bloom", "Раскрытие", "growth", 0.1, 30, 0.1, 1.3, "дн", true),
                    Num("wither", "Увядает через", "growth", 0, 60, 0.1, 0, "дн", hint: "0 — не вянет. Иначе лепестки опадают через столько дней после раскрытия (нужно, если дальше растёт плод)"),

                    Col("petalBase", "Лепесток у основания", "#c98b88"),
                    Col("petal", "Лепесток", "#dca7a1"),
                    Col("petalTip", "Кончик лепестка", "#eccac2"),
                    Col("centerColor", "Серединка", "#c99c50"),
                    Col("sepalColor", "Чашелистики", "#8f9c6c"),
                    Num("veins", "Прожилки", "color", 0, 1, 0.01, 0.3),
                }.Concat(Surface(0, "Глянец лепестков: у лютика — много, у большинства цветков — ноль", false)).Concat(new[]
                {
                    Num("irregular", "Неровность лепестков", "life", 0, 1, 0.01, 0.5),
                    Num("sway", "Трепет на ветру", "life", 0, 1, 0.01, 0.4),
                }).ToList(),
            },
            ["fruit"] = new TypeDef
            {
                id = "fruit", label = "Плод", icon = "fruit",
                about = "Завязь → плод → созревание. Обычно растёт из цветка",
                children = new string[0],
                defaultPlace = Obj("attach", "center", "count", 1, "angle", 0, "stagger", 0),
                prms = new List<ParamDef>
                {
                    Num("size", "Размер", "form", 0.003, 0.6, 0.001, 0.045, "м", true, true, "Радиус спелого плода"),
                    Num("elong", "Вытянутость", "form", 0.3, 5, 0.01, 0.85),
                    Int("lobes", "Доли", "form", 0, 16, 0, "Рёбра на плоде, как у тыквы или помидора"),
                    Num("lobeDepth", "Глубина долей", "form", 0, 0.6, 0.01, 0.12),
                    Num("point", "Заострённость низа", "form", 0, 1, 0.01, 0),
                    Num("dent", "Впадина у плодоножки", "form", 0, 1, 0.01, 0.3),
                    Num("stalk", "Плодоножка", "form", 0, 0.6, 0.002, 0.03, "м"),
                    Num("hang", "Свисание", "form", 0, 1, 0.01, 0.75, hint: "Насколько плод тянет вниз своим весом"),
                    Int("calyx", "Чашелистики", "form", 0, 12, 5),
                    Num("calyxSize", "Размер чашелистиков", "form", 0, 1.5, 0.01, 0.55),
                    Int("grains", "Зёрен в колоске", "form", 1, 6, 1, "Больше 1 — колосок: зёрна веером на одной карточке, которая всегда повёрнута к камере (2 треугольника)"),
                    Num("awn", "Ости", "form", 0, 6, 0.05, 0, hint: "Длина остей относительно зерна"),

                    Num("delay", "Задержка завязи", "growth", 0, 60, 0.05, 0.2, "дн", true),
                    Num("duration", "Рост плода", "growth", 0.1, 90, 0.1, 3, "дн", true),
                    Num("ripenDelay", "Созревание начинается через", "growth", 0, 90, 0.1, 2.5, "дн", true),
                    Num("ripen", "Созревание длится", "growth", 0.1, 60, 0.1, 2.5, "дн", true),

                    Col("unripe", "Незрелый", "#7f9b55"),
                    Col("ripe", "Спелый", "#c9503f"),
                    Num("turn", "Промежуточный цвет", "color", 0, 1, 0.01, 0, hint: "Созревание идёт через третий цвет (у томата — жёлто-оранжевый), а не прямой смесью незрелого и спелого"),
                    Col("turnColor", "Цвет при созревании", "#d99a3c").Show(WhenPositive("turn")),
                    Col("stalkColor", "Плодоножка и чашечка", "#7f9256"),
                    Col("awnColor", "Ости", "#d8c690").Show(WhenPositive("awn")),
                }.Concat(Surface(0.3, "Глянец кожицы: томат, вишня — много; яблоко — средне; персик, тыква — мало", true)).Concat(new[]
                {
                    Num("irregular", "Неровность", "life", 0, 1, 0.01, 0.4),
                    Num("sway", "Качание на ветру", "life", 0, 1, 0.01, 0.4),
                }).ToList(),
            },
            ["spines"] = new TypeDef
            {
                id = "spines", label = "Колючки", icon = "spines",
                about = "Пучки иголок или волосков",
                children = new string[0],
                defaultPlace = Obj("attach", "along", "count", 6, "angle", 90, "onRibs", true, "from", 0.05, "to", 0.95, "stagger", 0),
                prms = new List<ParamDef>
                {
                    Int("perCluster", "Иголок в пучке", "form", 1, 24, 5),
                    Num("length", "Длина", "form", 0.002, 0.4, 0.001, 0.03, "м", true, true),
                    Num("thickness", "Толщина", "form", 0.0003, 0.03, 0.0001, 0.0018, "м"),
                    Ang("spread", "Раскрытие пучка", "form", 0, 90, 1, 40),
                    Num("areole", "Опушка у основания", "form", 0, 1, 0.01, 0.5),

                    Num("delay", "Задержка появления", "growth", 0, 30, 0.05, 0.1, "дн"),
                    Num("duration", "Время роста", "growth", 0.1, 30, 0.1, 0.8, "дн"),

                    Col("color", "Цвет", "#ecdfc4"),
                    Col("tipColor", "Кончик", "#8c6c4c"),
                    Col("areoleColor", "Опушка", "#f4eee4"),
                },
            },
        };

        // ---------- помощники ----------
        public static double AsNum(object v) => v switch { double d => d, float f => f, int i => i, long l => l, bool b => b ? 1 : 0, _ => 0 };

        public static IEnumerable<ParamDef> ParamDefs(string type, bool isRoot) =>
            isRoot ? Types[type].prms : Placement.Concat(Types[type].prms);

        // тип → ключ → описание; без склейки строк: параметр читается на каждый орган, а их тысячи
        static readonly Dictionary<string, Dictionary<string, ParamDef>> defCache = new Dictionary<string, Dictionary<string, ParamDef>>();
        public static ParamDef FindDef(string type, string key)
        {
            string tk = type ?? "";
            if (!defCache.TryGetValue(tk, out var byKey)) defCache[tk] = byKey = new Dictionary<string, ParamDef>();
            if (byKey.TryGetValue(key, out var d)) return d;
            d = Placement.FirstOrDefault(p => p.key == key);
            if (d == null && type != null && Types.TryGetValue(type, out var T)) d = T.prms.FirstOrDefault(p => p.key == key);
            byKey[key] = d;
            return d;
        }

        /// <summary>«Сырое» значение параметра части (с подстановкой значения по умолчанию).</summary>
        public static object RawParam(Part part, string key)
        {
            if (part.prms != null && part.prms.TryGet(key, out var v) && v != null) return v;
            var d = FindDef(part.type, key);
            if (d == null) return null;
            var T = Types[part.type];
            if (T.defaultPlace != null && T.defaultPlace.Has(key)) return T.defaultPlace[key];
            return d.def;
        }
        /// <summary>Базовое значение без разброса и кривой.</summary>
        public static object BaseParam(Part part, string key)
        {
            var v = RawParam(part, key);
            return v is JObj o && o.Has("v") ? o["v"] : v;
        }
        public static double BaseNum(Part part, string key) => AsNum(BaseParam(part, key));

        static int idCounter;
        static readonly Random idRand = new Random();
        public static string NewId(string prefix = "p")
        {
            idCounter = (idCounter + 1) % 1000000;
            long t = DateTime.UtcNow.Ticks / 10000;
            string ts = ToB36(t);
            return prefix + ts.Substring(Math.Max(0, ts.Length - 5)) + ToB36(idCounter) + ToB36(idRand.Next(1296));
        }
        static string ToB36(long v)
        {
            const string d = "0123456789abcdefghijklmnopqrstuvwxyz";
            if (v == 0) return "0";
            var s = new System.Text.StringBuilder();
            while (v > 0) { s.Insert(0, d[(int)(v % 36)]); v /= 36; }
            return s.ToString();
        }

        public static Part NewPart(string type, string name = null)
        {
            var T = Types[type];
            return new Part { id = NewId(type.Substring(0, 1)), type = type, name = name ?? T.label, prms = T.defaultPlace != null ? T.defaultPlace.Clone() : new JObj() };
        }
        public static Species NewSpecies(string name = "Новый вид")
        {
            var root = NewPart("axis", "Стебель");
            root.prms = new JObj();
            root.prms["length"] = 1.2; root.prms["internodes"] = 7.0;
            root.children.Add(NewPart("leaf", "Листья"));
            root.children.Add(NewPart("flower", "Цветок"));
            return new Species { name = name, root = root };
        }

        public static void Walk(Part part, Action<Part, Part, int> fn, Part parent = null, int depth = 0)
        {
            fn(part, parent, depth);
            foreach (var c in part.children) Walk(c, fn, part, depth + 1);
        }
        public static (Part part, Part parent) FindPart(Part root, string id)
        {
            Part found = null, par = null;
            Walk(root, (p, parent, _) => { if (p.id == id) { found = p; par = parent; } });
            return (found, par);
        }

        /// <summary>Проверка вида после чтения: известные типы, уникальные id, дети разрешены.</summary>
        public static void Validate(Species s)
        {
            var ids = new HashSet<string>();
            void Check(Part p, Part parent)
            {
                if (!Types.ContainsKey(p.type)) throw new FormatException("Неизвестный тип части: " + p.type);
                if (parent != null && Array.IndexOf(Types[parent.type].children, p.type) < 0)
                    throw new FormatException($"Часть «{p.name}» ({p.type}) не может расти внутри «{parent.name}» ({parent.type})");
                if (string.IsNullOrEmpty(p.id) || !ids.Add(p.id)) p.id = NewId(p.type.Substring(0, 1));
                foreach (var c in p.children) Check(c, p);
            }
            if (s.root == null || s.root.type != "axis") throw new FormatException("Корневая часть вида должна быть осью");
            Check(s.root, null);
        }

        // ---------- значения параметров ----------
        public static List<double[]> ToCurve(object v)
        {
            if (!(v is List<object> l) || l.Count == 0) return null;
            var r = new List<double[]>(l.Count);
            foreach (var q in l) if (q is List<object> pt && pt.Count >= 2) r.Add(new[] { AsNum(pt[0]), AsNum(pt[1]) });
            return r.Count > 0 ? r : null;
        }
        public static List<object> FromCurve(List<double[]> pts) => pts?.Select(p => (object)new List<object> { p[0], p[1] }).ToList();
    }
}
