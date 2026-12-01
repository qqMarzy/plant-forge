// ============================================================================
//  Plant Forge · схема вида растения
//
//  Вид (species) — это дерево ЧАСТЕЙ. Каждая часть — один из пяти базовых
//  генераторов. Любой вид, от ромашки до кактуса, собирается из этих же пяти.
//
//    axis    Ось       — стебель, ветка, ствол, черешок сложного листа, тело кактуса
//    leaf    Лист      — лист, травинка, мясистый лист суккулента, лепесток-прицветник
//    flower  Цветок    — бутон → цветок → увядание; может нести плод
//    fruit   Плод      — завязь → плод → созревание (цвет меняется)
//    spines  Колючки   — пучки иголок, волоски
//
//  Значение параметра в файле — либо число/строка, либо объект
//    { "v": 1.2, "var": 0.1, "curve": [[0,0.6],[0.5,1],[1,0.4]] }
//      v      — базовое значение
//      var    — разброс: ±доля от диапазона параметра, своя для каждого органа
//      curve  — множитель 0..1 по положению на родителе (0 — низ, 1 — верх)
//
//  Эта же таблица — единственный источник правды для редактора (подписи,
//  диапазоны, подсказки) и для будущего плагина Unity.
// ============================================================================

export const FORMAT = 'plant-forge/species@1';

export const GROUPS = [
  { id: 'place', label: 'Где растёт' },
  { id: 'form', label: 'Размер и форма' },
  { id: 'bend', label: 'Изгиб' },
  { id: 'edge', label: 'Контур' },
  { id: 'growth', label: 'Рост' },
  { id: 'color', label: 'Цвет' },
  { id: 'life', label: 'Живость' },
];

// показывать параметр только при определённых значениях других параметров
const whenAttach = (...modes) => p => modes.includes(p.attach);

// ---------- расположение (для всех частей, кроме корневой) ----------
const PLACEMENT = [
  { key: 'attach', label: 'Где на родителе', group: 'place', type: 'enum', def: 'nodes',
    options: [
      ['nodes', 'В узлах'], ['along', 'Вдоль'], ['tip', 'На верхушке'],
      ['base', 'У основания'], ['center', 'В центре цветка'],
    ],
    hint: 'В узлах — как листья на стебле. Вдоль — равномерно по длине. На верхушке — цветок, зонтик. У основания — пучок, как у травы.' },
  { key: 'from', label: 'От', group: 'place', type: 'number', min: 0, max: 1, step: 0.01, def: 0, unit: '',
    show: whenAttach('nodes', 'along'), hint: 'Начало участка на родителе: 0 — низ, 1 — верх' },
  { key: 'to', label: 'До', group: 'place', type: 'number', min: 0, max: 1, step: 0.01, def: 1, unit: '',
    show: whenAttach('nodes', 'along'), hint: 'Конец участка на родителе' },
  { key: 'perNode', label: 'Сколько в узле', group: 'place', type: 'int', min: 1, max: 8, def: 1,
    show: whenAttach('nodes'), hint: '1 — по одному, 2 — супротивно, 3 и больше — мутовка' },
  { key: 'count', label: 'Количество', group: 'place', type: 'int', min: 1, max: 80, def: 5,
    show: whenAttach('along', 'tip', 'base', 'center') },
  { key: 'onRibs', label: 'По рёбрам родителя', group: 'place', type: 'bool', def: false,
    show: whenAttach('along'), hint: 'Для кактуса: количество — на каждое ребро' },
  { key: 'randomTurn', label: 'Случайный начальный поворот', group: 'place', type: 'bool', def: true,
    hint: 'Выключи, чтобы задать поворот вручную — например, чтобы листочки сложного листа лежали в одной плоскости' },
  { key: 'phase', label: 'Начальный поворот', group: 'place', type: 'angle', min: 0, max: 360, step: 1, def: 90,
    show: p => p.randomTurn === false },
  { key: 'turn', label: 'Поворот между соседними', group: 'place', type: 'angle', min: 0, max: 180, step: 0.5, def: 137.5,
    show: whenAttach('nodes', 'along', 'base'), hint: '137.5° — спираль, 180° — поочерёдно, 90° — накрест' },
  { key: 'angle', label: 'Угол от родителя', group: 'place', type: 'angle', min: 0, max: 180, step: 1, def: 55,
    vary: true, curve: true, hint: '0° — вдоль родителя, 90° — в сторону, больше 90° — вниз' },
  { key: 'jitter', label: 'Неровность по кругу', group: 'place', type: 'angle', min: 0, max: 90, step: 1, def: 12 },
  { key: 'skip', label: 'Пропуски', group: 'place', type: 'number', min: 0, max: 0.9, step: 0.01, def: 0,
    hint: 'Вероятность, что орган на своём месте не вырастет' },
  { key: 'stagger', label: 'Задержка между соседними', group: 'place', type: 'number', min: 0, max: 10, step: 0.05, def: 0.3, unit: 'дн',
    show: whenAttach('tip', 'base', 'along', 'center'), hint: 'Соседние органы появляются не одновременно, а по очереди' },
];

// ---------- типы частей ----------
export const TYPES = {
  axis: {
    label: 'Ось', icon: 'axis',
    about: 'Стебель, ветка, ствол, черешок сложного листа или тело кактуса',
    children: ['axis', 'leaf', 'flower', 'fruit', 'spines'],
    defaultPlace: { attach: 'along', from: 0.45, to: 0.9, count: 3, angle: 45, turn: 137.5 },
    params: [
      { key: 'length', label: 'Длина', group: 'form', type: 'number', min: 0.005, max: 8, step: 0.005, def: 1.5, unit: 'м', vary: true, curve: true },
      { key: 'internodes', label: 'Междоузлий', group: 'form', type: 'int', min: 1, max: 40, def: 8,
        hint: 'На сколько отрезков делится ось. Листья «в узлах» сидят на их стыках' },
      { key: 'spacing', label: 'Узлы гуще у основания', group: 'form', type: 'number', min: -1, max: 2.5, step: 0.05, def: 0.6,
        hint: '0 — равномерно; больше — внизу короткие междоузлия (розетка), меньше — наоборот' },
      { key: 'thickness', label: 'Толщина', group: 'form', type: 'number', min: 0.001, max: 0.8, step: 0.001, def: 0.05, unit: 'м', vary: true, curve: true },
      { key: 'tip', label: 'Толщина у верхушки', group: 'form', type: 'number', min: 0, max: 1.5, step: 0.01, def: 0.38,
        hint: 'Доля от толщины у основания' },
      { key: 'profile', label: 'Профиль толщины', group: 'form', type: 'curve', def: null,
        hint: 'Как меняется толщина по длине самой оси — бочонок, бутылка, конус' },
      { key: 'ribs', label: 'Рёбра', group: 'form', type: 'int', min: 0, max: 32, def: 0, hint: '0 — круглое сечение, как у стебля; 8–20 — кактус' },
      { key: 'ribDepth', label: 'Глубина рёбер', group: 'form', type: 'number', min: 0, max: 0.6, step: 0.01, def: 0.15 },
      { key: 'cap', label: 'Округлость верхушки', group: 'form', type: 'number', min: 0, max: 1.5, step: 0.01, def: 0.3 },
      { key: 'flare', label: 'Расширение у основания', group: 'form', type: 'number', min: 0, max: 1.5, step: 0.01, def: 0 },
      { key: 'swell', label: 'Утолщения в узлах', group: 'form', type: 'number', min: 0, max: 0.6, step: 0.01, def: 0.15 },
      { key: 'pipe', label: 'Толщина от веток', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0,
        hint: 'Правило да Винчи: ниже каждой ветки ось толще ровно на неё. Ствол сам утолщается вместе с кроной, а ветка никогда не толще ствола' },

      { key: 'curvature', label: 'Изгиб', group: 'bend', type: 'angle', min: 0, max: 180, step: 1, def: 15, vary: true },
      { key: 'gravity', label: 'Тянется вверх / свисает', group: 'bend', type: 'number', min: -1, max: 1, step: 0.01, def: 0, vary: true,
        hint: 'Плюс — выпрямляется к свету, минус — свисает под своим весом' },
      { key: 'wobble', label: 'Извилистость', group: 'bend', type: 'angle', min: 0, max: 40, step: 0.5, def: 4 },
      { key: 'nod', label: 'Поникание молодой верхушки', group: 'bend', type: 'angle', min: 0, max: 60, step: 1, def: 12,
        hint: 'Пока растёт, кончик клонится, потом выпрямляется — это и даёт «живость»' },
      { key: 'climb', label: 'Цепкость', group: 'bend', type: 'number', min: 0, max: 1, step: 0.01, def: 0,
        hint: 'Лазает по опорам: рядом со стеной ось поворачивает к ней, цепляется и ползёт вверх. Без опоры — растёт как обычно' },
      { key: 'sag', label: 'Прогиб под плодами', group: 'bend', type: 'number', min: 0, max: 1, step: 0.01, def: 0,
        hint: 'Ось клонится под весом своих плодов: чем они тяжелее, а ось тоньше, тем сильнее. Плоды ещё маленькие — ось прямая' },
      { key: 'coil', label: 'Завиток на конце', group: 'bend', type: 'angle', min: 0, max: 720, step: 5, def: 0,
        hint: 'Кончик закручивается улиткой: усики, молодой папоротник' },
      { key: 'helix', label: 'Закрутка спиралью', group: 'bend', type: 'angle', min: 0, max: 1440, step: 5, def: 0,
        hint: 'Плоскость изгиба поворачивается вдоль оси — изгиб и завиток становятся пружиной' },

      { key: 'delay', label: 'Задержка появления', group: 'growth', type: 'number', min: 0, max: 60, step: 0.05, def: 0.2, unit: 'дн', vary: true, curve: true },
      { key: 'duration', label: 'Время роста', group: 'growth', type: 'number', min: 0.1, max: 90, step: 0.1, def: 4, unit: 'дн', vary: true, curve: true },

      { key: 'colorBase', label: 'Цвет у основания', group: 'color', type: 'color', def: '#857f5e' },
      { key: 'color', label: 'Основной цвет', group: 'color', type: 'color', def: '#8f9c6c' },
      { key: 'colorYoung', label: 'Молодой побег', group: 'color', type: 'color', def: '#a9b872' },
      { key: 'bark', label: 'Кора', group: 'color', type: 'number', min: 0, max: 1, step: 0.01, def: 0,
        hint: 'Трещины коры рисует шейдер — полигонов не добавляет' },

      { key: 'sway', label: 'Гибкость на ветру', group: 'life', type: 'number', min: 0, max: 1, step: 0.01, def: 0.5 },
    ],
  },

  leaf: {
    label: 'Лист', icon: 'leaf',
    about: 'Лист, травинка, мясистый лист суккулента',
    children: [],
    defaultPlace: { attach: 'nodes', perNode: 1, angle: 55, turn: 137.5, from: 0.05, to: 0.95 },
    params: [
      { key: 'length', label: 'Длина', group: 'form', type: 'number', min: 0.005, max: 2.5, step: 0.005, def: 0.6, unit: 'м', vary: true, curve: true },
      { key: 'width', label: 'Ширина', group: 'form', type: 'number', min: 0.01, max: 1.5, step: 0.01, def: 0.4, vary: true, curve: true,
        hint: 'Доля от длины' },
      { key: 'widest', label: 'Где шире всего', group: 'form', type: 'number', min: 0.15, max: 0.85, step: 0.01, def: 0.4,
        hint: 'Ближе к 0 — у основания, ближе к 1 — у кончика' },
      { key: 'pointy', label: 'Заострённость', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0.45 },
      { key: 'petiole', label: 'Черешок', group: 'form', type: 'number', min: 0, max: 0.6, step: 0.01, def: 0.12, hint: 'Доля длины' },
      { key: 'petioleWidth', label: 'Толщина черешка', group: 'form', type: 'number', min: 0.001, max: 0.06, step: 0.001, def: 0.014, unit: 'м' },
      { key: 'thickness', label: 'Мясистость', group: 'form', type: 'number', min: 0, max: 0.5, step: 0.005, def: 0.03,
        hint: 'Толщина пластины: 0.03 — обычный лист, 0.2 и больше — суккулент' },

      { key: 'fold', label: 'Сгиб по жилке', group: 'bend', type: 'number', min: 0, max: 1, step: 0.01, def: 0.14 },
      { key: 'droop', label: 'Провисание', group: 'bend', type: 'angle', min: -60, max: 180, step: 1, def: 35, vary: true, curve: true },
      { key: 'curl', label: 'Загиб краёв', group: 'bend', type: 'number', min: -1, max: 1, step: 0.01, def: 0.05 },
      { key: 'wave', label: 'Волнистость края', group: 'bend', type: 'number', min: 0, max: 1, step: 0.01, def: 0.1,
        hint: 'Крупная волна — геометрией вблизи, мелкая рябь — шейдером' },

      { key: 'cluster', label: 'Листьев на карточке', group: 'form', type: 'int', min: 1, max: 15, def: 1,
        hint: 'Больше 1 — веточка-карточка: шейдер рисует на ней столько листочков (форма, зубчики, жилки — от этого листа), а полигонов как у одного листа. Длина и ширина — всей веточки' },
      { key: 'teeth', label: 'Зубчики по краю', group: 'edge', type: 'int', min: 0, max: 60, def: 0,
        hint: 'Контур рисует шейдер: сколько угодно зубчиков, лопастей и выемок — ни одного лишнего полигона' },
      { key: 'teethDepth', label: 'Глубина зубчиков', group: 'edge', type: 'number', min: 0.01, max: 0.99, step: 0.01, def: 0.3,
        show: p => (p.teeth || 0) > 0 },
      { key: 'lobes', label: 'Лопасти', group: 'edge', type: 'int', min: 0, max: 9, def: 0, hint: 'Глубокие выемки по краю, как у дуба' },
      { key: 'lobeDepth', label: 'Глубина лопастей', group: 'edge', type: 'number', min: 0.01, max: 0.95, step: 0.01, def: 0.4,
        show: p => (p.lobes || 0) > 0 },
      { key: 'notch', label: 'Выемка на кончике', group: 'edge', type: 'number', min: 0, max: 1, step: 0.01, def: 0 },
      { key: 'heart', label: 'Сердцевидное основание', group: 'edge', type: 'number', min: 0, max: 1, step: 0.01, def: 0 },

      { key: 'delay', label: 'Задержка появления', group: 'growth', type: 'number', min: 0, max: 30, step: 0.05, def: 0.1, unit: 'дн', vary: true, curve: true },
      { key: 'duration', label: 'Время роста', group: 'growth', type: 'number', min: 0.1, max: 30, step: 0.1, def: 1.4, unit: 'дн', vary: true },

      { key: 'color', label: 'Цвет', group: 'color', type: 'color', def: '#71845a' },
      { key: 'colorLight', label: 'Жилка и изнанка', group: 'color', type: 'color', def: '#aab686' },
      { key: 'colorYoung', label: 'Молодой лист', group: 'color', type: 'color', def: '#a9b872' },
      { key: 'tipColor', label: 'Цвет кончика', group: 'color', type: 'color', def: '#b06a6a' },
      { key: 'tipAmount', label: 'Сколько кончика окрашено', group: 'color', type: 'number', min: 0, max: 1, step: 0.01, def: 0 },
      { key: 'veins', label: 'Жилки', group: 'color', type: 'number', min: 0, max: 1, step: 0.01, def: 0.5 },
      { key: 'shade', label: 'Тень внутри кроны', group: 'color', type: 'number', min: 0, max: 1, step: 0.01, def: 0,
        hint: 'Листья в глубине кроны, у ствола и смотрящие вниз темнее, снаружи и сверху — светлее. Крона читается объёмной; стоит ноль полигонов' },

      { key: 'irregular', label: 'Неровность', group: 'life', type: 'number', min: 0, max: 1, step: 0.01, def: 0.5,
        hint: 'Скрутка, изгиб вбок и разные половинки — чтобы листья не были одинаковыми' },
      { key: 'sway', label: 'Трепет на ветру', group: 'life', type: 'number', min: 0, max: 1, step: 0.01, def: 0.5 },
    ],
  },

  flower: {
    label: 'Цветок', icon: 'flower',
    about: 'Бутон → цветок → увядание. Может нести плод',
    children: ['fruit'],
    defaultPlace: { attach: 'tip', count: 1, angle: 0 },
    params: [
      { key: 'size', label: 'Длина лепестка', group: 'form', type: 'number', min: 0.01, max: 1, step: 0.005, def: 0.36, unit: 'м', vary: true, curve: true },
      { key: 'petals', label: 'Лепестков', group: 'form', type: 'int', min: 2, max: 48, def: 6 },
      { key: 'layers', label: 'Слоёв лепестков', group: 'form', type: 'int', min: 1, max: 4, def: 1 },
      { key: 'width', label: 'Ширина лепестка', group: 'form', type: 'number', min: 0.04, max: 1.4, step: 0.01, def: 0.55, hint: 'Доля от длины' },
      { key: 'widest', label: 'Где шире всего', group: 'form', type: 'number', min: 0.2, max: 0.9, step: 0.01, def: 0.65 },
      { key: 'round', label: 'Округлость кончика', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0.75 },
      { key: 'open', label: 'Раскрытие', group: 'form', type: 'angle', min: 0, max: 170, step: 1, def: 68, vary: true },
      { key: 'cup', label: 'Чашечка', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0.25 },
      { key: 'curl', label: 'Изгиб лепестка', group: 'form', type: 'angle', min: -80, max: 80, step: 1, def: 8, hint: 'Плюс — кончики наружу, минус — внутрь' },
      { key: 'ruffle', label: 'Волнистость', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0.2 },
      { key: 'center', label: 'Серединка', group: 'form', type: 'number', min: 0, max: 0.4, step: 0.002, def: 0.06, unit: 'м' },
      { key: 'centerHeight', label: 'Выпуклость серединки', group: 'form', type: 'number', min: 0, max: 2, step: 0.01, def: 0.55 },
      { key: 'sepals', label: 'Чашелистики', group: 'form', type: 'int', min: 0, max: 12, def: 5 },
      { key: 'sepalSize', label: 'Размер чашелистиков', group: 'form', type: 'number', min: 0, max: 1.2, step: 0.01, def: 0.42 },
      { key: 'tube', label: 'Трубка цветка', group: 'form', type: 'number', min: 0, max: 2, step: 0.01, def: 0,
        hint: 'Вытянутое основание цветка, покрытое чешуйками (кактусы, фуксии). Длина — в долях размера цветка; чешуйки рисует шейдер' },
      { key: 'stalk', label: 'Цветоножка', group: 'form', type: 'number', min: 0, max: 0.4, step: 0.001, def: 0, unit: 'м',
        hint: 'Тонкий стебелёк между осью и цветком; под весом плода он изгибается' },
      { key: 'notch', label: 'Выемка на лепестке', group: 'edge', type: 'number', min: 0, max: 1, step: 0.01, def: 0 },
      { key: 'fringe', label: 'Бахрома', group: 'edge', type: 'number', min: 0, max: 0.95, step: 0.01, def: 0, hint: 'Зубчатый край, как у гвоздики' },

      { key: 'delay', label: 'Задержка появления', group: 'growth', type: 'number', min: 0, max: 60, step: 0.05, def: 0.3, unit: 'дн', vary: true, curve: true },
      { key: 'bud', label: 'Бутон', group: 'growth', type: 'number', min: 0.1, max: 30, step: 0.1, def: 1.2, unit: 'дн', vary: true },
      { key: 'bloom', label: 'Раскрытие', group: 'growth', type: 'number', min: 0.1, max: 30, step: 0.1, def: 1.3, unit: 'дн', vary: true },
      { key: 'wither', label: 'Увядает через', group: 'growth', type: 'number', min: 0, max: 60, step: 0.1, def: 0, unit: 'дн',
        hint: '0 — не вянет. Иначе лепестки опадают через столько дней после раскрытия (нужно, если дальше растёт плод)' },

      { key: 'petalBase', label: 'Лепесток у основания', group: 'color', type: 'color', def: '#c98b88' },
      { key: 'petal', label: 'Лепесток', group: 'color', type: 'color', def: '#dca7a1' },
      { key: 'petalTip', label: 'Кончик лепестка', group: 'color', type: 'color', def: '#eccac2' },
      { key: 'centerColor', label: 'Серединка', group: 'color', type: 'color', def: '#c99c50' },
      { key: 'sepalColor', label: 'Чашелистики', group: 'color', type: 'color', def: '#8f9c6c' },
      { key: 'veins', label: 'Прожилки', group: 'color', type: 'number', min: 0, max: 1, step: 0.01, def: 0.3 },

      { key: 'irregular', label: 'Неровность лепестков', group: 'life', type: 'number', min: 0, max: 1, step: 0.01, def: 0.5 },
      { key: 'sway', label: 'Трепет на ветру', group: 'life', type: 'number', min: 0, max: 1, step: 0.01, def: 0.4 },
    ],
  },

  fruit: {
    label: 'Плод', icon: 'fruit',
    about: 'Завязь → плод → созревание. Обычно растёт из цветка',
    children: [],
    defaultPlace: { attach: 'center', count: 1, angle: 0, stagger: 0 },
    params: [
      { key: 'size', label: 'Размер', group: 'form', type: 'number', min: 0.003, max: 0.6, step: 0.001, def: 0.045, unit: 'м', vary: true, curve: true,
        hint: 'Радиус спелого плода' },
      { key: 'elong', label: 'Вытянутость', group: 'form', type: 'number', min: 0.3, max: 5, step: 0.01, def: 0.85 },
      { key: 'lobes', label: 'Доли', group: 'form', type: 'int', min: 0, max: 16, def: 0, hint: 'Рёбра на плоде, как у тыквы или помидора' },
      { key: 'lobeDepth', label: 'Глубина долей', group: 'form', type: 'number', min: 0, max: 0.6, step: 0.01, def: 0.12 },
      { key: 'point', label: 'Заострённость низа', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0 },
      { key: 'dent', label: 'Впадина у плодоножки', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0.3 },
      { key: 'stalk', label: 'Плодоножка', group: 'form', type: 'number', min: 0, max: 0.6, step: 0.002, def: 0.03, unit: 'м' },
      { key: 'hang', label: 'Свисание', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0.75, hint: 'Насколько плод тянет вниз своим весом' },
      { key: 'calyx', label: 'Чашелистики', group: 'form', type: 'int', min: 0, max: 12, def: 5 },
      { key: 'calyxSize', label: 'Размер чашелистиков', group: 'form', type: 'number', min: 0, max: 1.5, step: 0.01, def: 0.55 },
      { key: 'grains', label: 'Зёрен в колоске', group: 'form', type: 'int', min: 1, max: 6, def: 1,
        hint: 'Больше 1 — колосок: зёрна веером на одной карточке, которая всегда повёрнута к камере (2 треугольника)' },
      { key: 'awn', label: 'Ости', group: 'form', type: 'number', min: 0, max: 6, step: 0.05, def: 0, hint: 'Длина остей относительно зерна' },

      { key: 'delay', label: 'Задержка завязи', group: 'growth', type: 'number', min: 0, max: 60, step: 0.05, def: 0.2, unit: 'дн', vary: true },
      { key: 'duration', label: 'Рост плода', group: 'growth', type: 'number', min: 0.1, max: 90, step: 0.1, def: 3, unit: 'дн', vary: true },
      { key: 'ripenDelay', label: 'Созревание начинается через', group: 'growth', type: 'number', min: 0, max: 90, step: 0.1, def: 2.5, unit: 'дн', vary: true },
      { key: 'ripen', label: 'Созревание длится', group: 'growth', type: 'number', min: 0.1, max: 60, step: 0.1, def: 2.5, unit: 'дн', vary: true },

      { key: 'unripe', label: 'Незрелый', group: 'color', type: 'color', def: '#7f9b55' },
      { key: 'ripe', label: 'Спелый', group: 'color', type: 'color', def: '#c9503f' },
      { key: 'stalkColor', label: 'Плодоножка и чашечка', group: 'color', type: 'color', def: '#7f9256' },
      { key: 'awnColor', label: 'Ости', group: 'color', type: 'color', def: '#d8c690', show: p => (p.awn || 0) > 0 },
      { key: 'gloss', label: 'Блеск', group: 'color', type: 'number', min: 0, max: 1, step: 0.01, def: 0.3 },

      { key: 'irregular', label: 'Неровность', group: 'life', type: 'number', min: 0, max: 1, step: 0.01, def: 0.4 },
      { key: 'sway', label: 'Качание на ветру', group: 'life', type: 'number', min: 0, max: 1, step: 0.01, def: 0.4 },
    ],
  },

  spines: {
    label: 'Колючки', icon: 'spines',
    about: 'Пучки иголок или волосков',
    children: [],
    defaultPlace: { attach: 'along', count: 6, angle: 90, onRibs: true, from: 0.05, to: 0.95, stagger: 0 },
    params: [
      { key: 'perCluster', label: 'Иголок в пучке', group: 'form', type: 'int', min: 1, max: 24, def: 5 },
      { key: 'length', label: 'Длина', group: 'form', type: 'number', min: 0.002, max: 0.4, step: 0.001, def: 0.03, unit: 'м', vary: true, curve: true },
      { key: 'thickness', label: 'Толщина', group: 'form', type: 'number', min: 0.0003, max: 0.03, step: 0.0001, def: 0.0018, unit: 'м' },
      { key: 'spread', label: 'Раскрытие пучка', group: 'form', type: 'angle', min: 0, max: 90, step: 1, def: 40 },
      { key: 'areole', label: 'Опушка у основания', group: 'form', type: 'number', min: 0, max: 1, step: 0.01, def: 0.5 },

      { key: 'delay', label: 'Задержка появления', group: 'growth', type: 'number', min: 0, max: 30, step: 0.05, def: 0.1, unit: 'дн' },
      { key: 'duration', label: 'Время роста', group: 'growth', type: 'number', min: 0.1, max: 30, step: 0.1, def: 0.8, unit: 'дн' },

      { key: 'color', label: 'Цвет', group: 'color', type: 'color', def: '#ecdfc4' },
      { key: 'tipColor', label: 'Кончик', group: 'color', type: 'color', def: '#8c6c4c' },
      { key: 'areoleColor', label: 'Опушка', group: 'color', type: 'color', def: '#f4eee4' },
    ],
  },
};

// ---------- помощники ----------
export function paramDefs(type, isRoot) {
  const T = TYPES[type];
  return isRoot ? T.params : PLACEMENT.concat(T.params);
}

const defCache = {};
export function findDef(type, key) {
  const ck = type + '.' + key;
  if (defCache[ck] !== undefined) return defCache[ck];
  const d = PLACEMENT.find(p => p.key === key) || TYPES[type].params.find(p => p.key === key) || null;
  defCache[ck] = d;
  return d;
}

// «сырое» значение параметра части (с подстановкой значения по умолчанию)
export function rawParam(part, key) {
  const v = part.params ? part.params[key] : undefined;
  if (v !== undefined) return v;
  const d = findDef(part.type, key);
  if (!d) return undefined;
  if (TYPES[part.type].defaultPlace && key in TYPES[part.type].defaultPlace) return TYPES[part.type].defaultPlace[key];
  return d.def;
}

// базовое значение без разброса и кривой (для показа в редакторе)
export function baseParam(part, key) {
  const v = rawParam(part, key);
  return (v && typeof v === 'object' && !Array.isArray(v) && 'v' in v) ? v.v : v;
}

let idCounter = 0;
export function newId(prefix = 'p') {
  idCounter = (idCounter + 1) % 1e6;
  return prefix + Date.now().toString(36).slice(-5) + idCounter.toString(36) + Math.floor(Math.random() * 1296).toString(36);
}

export function newPart(type, name) {
  const T = TYPES[type];
  return { id: newId(type[0]), type, name: name || T.label, params: Object.assign({}, T.defaultPlace || {}), children: [] };
}

export function newSpecies(name = 'Новый вид') {
  const root = newPart('axis', 'Стебель');
  root.params = { length: 1.2, internodes: 7 };
  const leaf = newPart('leaf', 'Листья');
  const flower = newPart('flower', 'Цветок');
  root.children.push(leaf, flower);
  return { format: FORMAT, name, root };
}

// обход дерева частей
export function walkParts(part, fn, parent = null, depth = 0) {
  fn(part, parent, depth);
  for (const c of part.children || []) walkParts(c, fn, part, depth + 1);
}
export function findPart(root, id) {
  let found = null, par = null;
  walkParts(root, (p, parent) => { if (p.id === id) { found = p; par = parent; } });
  return found ? { part: found, parent: par } : null;
}
