# Стенд разработчика (не входит в пакет)

Папку `PFDev` кладут в `Assets/` тестового проекта Unity рядом с пакетом в `Packages/com.qqmarzy.plantforge`.

- `Harness/` — читает команды из `<проект>/PFDev/cmd.txt` (по строке на команду) и пишет журналы в ту же папку:
  `compile.log` (ошибки компиляции), `console.log` (консоль), `result.log` (ответы), `beat.txt` (жив ли редактор).
  Команды: `refresh` (импорт изменённых файлов + Refresh; остальные строки выполнятся после перезагрузки кода),
  `reimport <путь>`, `invoke <Тип> <Метод> [аргументы]`, `shaders <имя>…`, `console`, `clear`, `menu <путь>`, `play`, `stop`, `save`,
  `trash <путь>` (свой черновик из `Assets/PFDev/…` — в корзину системы; другие пути отклоняются).
- `Tools/Parity.cs` — сверка C#-ядра с JS-эталоном: `node unity/tools/parity-ref.mjs > <проект>/PFDev/parity-ref.json`,
  затем `invoke PFDev.Parity Run` → `PFDev/parity.txt`. Ядро 0.4 совпадало с JS 0.3 до бита (72/72); после этого
  C# развивается дальше (облака листвы у лиан), и сверка нужна только для частей, которые не менялись.
- `Tools/Shots.cs` — снимки в `PFDev/shots/*.png`: `invoke PFDev.Shots Suite`, `Lineup 0 1 7 имя`,
  `One tomato 1 7 0 160 10 имя`, `Grow tomato 7 имя`, `LodSheet all 1 7 имя 270`, `PlayTest`/`PlayClean`, `Open tomato`.
  `ScaleLineup 7 имя` — все виды в одном масштабе рядом с человеком 1.8 м; `ReserializePresets` — пересохранить .meta видов.
- `Tools/GardenScene.cs` — сцена «Сад» для прогулки (`invoke PFDev.GardenScene Build`, открыть — `Open`, снимок глазами игрока — `Shot имя`).
- `Tools/GrowTest.cs` — плавность роста в Play Mode: `invoke PFDev.GrowTest Run 40 0 * True` (все растения снова с семечка,
  40 с замеров каждого кадра → `result.log` и `shots/grow.csv`); ролик — `Film x y z tx ty tz секунды кадров/с скорость`
  → `shots/film/*.jpg`.
- `Tools/Studio.cs` — студийные снимки для художественной проверки: `invoke PFDev.Studio Setup` (сцена-стенд — копия сада
  без растений), `All <метка>` (эхеверия, ромашка, томат: рост 0–100 %, 6 зёрен, ракурсы, крупные планы, LOD0–3),
  `Audit <метка>` (все 8 видов), `Film <вид> <метка> <кадров>` (в Play Mode: рост через публичный API, MP4),
  `Many <вид> <метка> <рядов>` (ряды по 8 взрослых, зёрна 101, 102, … — узнаётся ли вид у любого зерна).
  Studio открывает свою сцену вместо открытой; если в открытых сценах есть несохранённые изменения — отказывается.
  Камеры рядов и ракурсов запоминаются в `PFDev/shots/studio/frames.json` — «до» и «после» снимаются с одних точек.
  Листы до/после собирают `scripts/studio-compare.py` и `scripts/studio-sheet.py` (Python + Pillow).
- `Tools/Bench.cs` — стоимость генерации: `invoke PFDev.Bench Gen 15` (сборка вида и уровней 0–3 у каждого вида, медиана
  из N; перед каждым шагом — сборка мусора вне замера, иначе пауза сборщика от мусора прошлого шага попадает в чужой
  уровень). `Parts <вид> <уровень> <N>` — сколько стоит каждая часть вида (время уровня без неё). Сравнить версии
  генератора: положить старые `Runtime/Core/*.cs` и пресеты из git, `refresh`, `Gen 15`, вернуть новые, `Gen 15`.
  `Seeds <вид> <N>` — разброс взрослых растений по зёрнам 1…N: высота, ширина, органы, цветки, плоды, треугольники.
  `Ids <N> <id,id,…>` — то же, что `Gen`, для своих видов (например, вариантов из `Variants/`).
- `Tools/Stand.cs` — стенды для художественной приёмки: `invoke PFDev.Stand Run <задание>` читает `PFDev/jobs/<задание>.json`
  и снимает в `PFDev/shots/stand/<задание>/`. Сцены — превью (открытые сцены и настройки графики проекта не трогаются):
  `look` — `gray` (серый демо-стенд) или `cozy` (уютная комната с естественным светом, мебель `table`/`bench`,
  простые терракотовые горшки по размеру растения). Растение: вид (id или имя ассета), зерно, рост, место, `material`
  (`classic` — свет 0.6 без изменений: «Классический свет», «Свет в тени» 0.3, «Цвет тени» (0.8, 0.8, 1)).
  Снимок: `orbit` (расстояние, высота камеры — 1.68 = глаза игрока), `fit`, `part` (крупный план органа части),
  `look` (точки камеры и цели); `lod` −1 — уровень выбирается как в игре. Ветер на время снимков выключен.
  Задание приёмки 0.6.1 — `stand-jobs/acceptance-0.6.1.json` (строит `scripts/acceptance-job.py`), листы —
  `scripts/acceptance-sheets.py <папка снимков> <папка листов>`.
- `Variants/` — варианты видов для сравнения и выбора (не входят в пакет): «Томат A (0.6)» (пресет 0.6), «Томат 0.5» (форма 0.5), «Томат B», «Томат C» (B и C строятся из A),
  «Эхеверия B», «Ромашка B». Пересобираются из пресетов пакета: `python3 scripts/tomato-variants.py`,
  `python3 scripts/echeveria-daisy-variants.py`.
- `Tools/TerrainCheck.cs` — проверка «Сетка — пол (Terrain)»: `invoke PFDev.TerrainCheck Run <метка>` строит ландшафт с
  холмом и дырами в сцене-превью (открытые сцены не трогает), снимает с «Draw Instanced» и без; пробы в центрах дыр
  должны видеть пурпурный фон → `shots/terrain/`.
- `Tools/ApiTest.cs` — автотесты публичного API растения (создание, возраст, состояние, события, повторяемость формы,
  все виды): в Play Mode `invoke PFDev.ApiTest Run` → `result.log`. Кадры гонит сам (`EditorApplication.Step`).
  Если `GrowingPlant` в проекте сам меняет зерно (правка в `Awake`), тест предупреждает: проверки повторяемости тогда не сравнимы.
  `invoke PFDev.ApiTest ProbeSettle Ромашка 12` — растения в Auto (рост, пауза) и External (ступени), доводятся ли точно; при сбое —
  состояние каждого уровня (собранный возраст, вторая форма, ждущая пара).
- Листья 0.7: образцы — `Assets/PFDev/Variants/Листья` (`unity/dev/scripts/leaf-specimens.py` пересобирает их и задание
  `stand-jobs/leaf-gallery.json`: вид сверху на каждый лист); пресет «Монстера» — `unity/dev/scripts/monstera.py <файл>`.
  Задание `stand-jobs/acceptance-0.7.json` — девять видов, крупные планы стыков томата, монстера.
- `Tools/Pump.cs` — кадры Play Mode по одному, когда редактор их сам не гонит (экран выключен, окно не в фокусе):
  `invoke PFDev.Pump Start 1520`; время шага — стоимость кадра (`PUMP: …` в `result.log`).
- `Tools/PlayerBuild.cs` + `Examples/PlayerApiSmoke.cs` — проверка API в собранной игре: `invoke PFDev.PlayerBuild Build`
  (сад → `Builds/ApiSmoke`), затем `invoke PFDev.PlayerBuild Smoke` (игра с `-batchmode -nographics -pfApiSmoke`) →
  `PFDev/api-smoke.log`. `Examples/` кладётся в `Assets/PFDev/Examples` (сборка Assembly-CSharp); туда же — копия
  примера пакета `Samples~/GameApi/PlantApiExamples.cs` и `ReadmeSnippets.cs` из `node unity/tools/readme-snippets.mjs`
  (все примеры кода из README пакета должны компилироваться).
- `Tools/PlayerTest.cs` — игрок в Play Mode без клавиатуры: `invoke PFDev.PlayerTest Run`.
- Скрипты для пресетов (node, ядро JS = C# в режиме замера): `unity/tools/fit.mjs вход выход h|w цель [all|axis|names:Части]`
  подгоняет вид под высоту или ширину взрослого растения, `unity/tools/meas.mjs файлы…` — размеры взрослых.
