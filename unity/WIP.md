# Plant Forge 0.4 → плагин Unity: заметка, где остановился (2026-12-01)

## Решения пользователя
- Unity 6.6 (6000.6.9f1), URP. Проверка — на его ПК (Windows): проект D:\UnityProjects\PlantForgeLab
  уже создан через Unity Hub (шаблон Universal 3D). Доступ к папке проекта ещё НЕ выдан:
  запрос всплывает на самом ПК — попросить подтвердить или добавить папку в приложении Claude
  на ПК («+» → Add folder). Управление экраном (Unity Hub, Unity) уже разрешено.
- Веб-редактор заморожен на 0.3: в main не сливать изменения src/ (только unity/ и docs/).
- Томат: «стебель нормальный, а веточки с листочками слишком тонкие» — исправлено (0.0042 → 0.0085).
- Лоза — как на его фото плюща: отдельные плети с листьями по сторонам, между ними видна стена — сделано (preset vine = «Плющ»).
- Общий стиль у всех примеров; текстуры не трогать — ими займёмся позже; главное — конструктор.

## Сделано в ветке unity
- JS-эталон (src/core/build.js): листья на стене поочерёдно по сторонам плети; лазающие дети у стены
  раскладываются веером в плоскости стены (треугольная волна азимута, на лежачем родителе — к свету);
  подъём по стене только от gravity; на силуэте (LOD3) листья до ~8 px — облака (cluster 1.7).
- Пресеты: плющ (усы у земли + плети), томат толще веточки, ромашка/берёза чуть толще.
- C# ядро (не компилировалось!): Runtime/Core/PFMath.cs, Json.cs, Schema.cs, Compile.cs, MeshData.cs,
  Build.cs — перенос 1:1 на double (JsRound вместо Math.Round, тот же порядок вызовов ГСЧ).
- Runtime/Shaders/PlantForgeCommon.hlsl — контуры листьев, карточки, ленты, ветер, поверхность.
  Требует до include: CBUFFER UnityPerMaterial c _Tint, _WindScale (и др.), глобальный float4 _PFWind.

## Дальше
1. PlantForge.shader: ForwardLit (своё освещение: GetMainLight + LIGHT_LOOP_BEGIN с переменной inputData,
   просвет, подъём тени, блеск; AlphaClip URP для A2C; LOD crossfade; тень карточек по их центру),
   ShadowCaster (_LightDirection/_LightPosition, ApplyShadowBias), DepthOnly, DepthNormals.
2. PlantForgeImpostor.shader: луч × эллипсоид с долями, SV_Depth, тень — луч от света.
3. Runtime: PlantSpecies (ScriptableObject с JSON), GrowingPlant (LODGroup из 4 детей, пороги LODS.screen,
   пересборка по шагу возраста, стена: расстояние назад / рейкаст), PlantMesh (PlantVertex → Mesh,
   2 сабмеша), PlantForgeWind (глобальный _PFWind), материалы в Resources.
4. Editor (UI Toolkit): дерево частей, параметры по группам, ƒ (разброс + кривая), цвета, превью-растение
   в сцене, рост/зерно/LOD/треугольники, пресеты, запекание в префаб, импорт/экспорт JSON.
   asmdef’ы, package.json, .meta с GUID для установки по git URL.
5. Пресеты → JSON (node-скрипт из src/presets) в Runtime/Presets.
6. Стенд в тестовом проекте Assets/PFDev (свой asmdef): командный файл → AssetDatabase.Refresh,
   ошибки компиляции (CompilationPipeline) в файл, отчёт сверки с JS (органы/треугольники по LOD),
   снимки всех примеров PNG.
7. Проверка, документация, push ветки, в main — только unity/ и docs/, ответ пользователю по-русски.
