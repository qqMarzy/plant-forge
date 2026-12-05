# Стенд разработчика (не входит в пакет)

Папку `PFDev` кладут в `Assets/` тестового проекта Unity рядом с пакетом в `Packages/com.qqmarzy.plantforge`.

- `Harness/` — читает команды из `<проект>/PFDev/cmd.txt` (по строке на команду) и пишет журналы в ту же папку:
  `compile.log` (ошибки компиляции), `console.log` (консоль), `result.log` (ответы), `beat.txt` (жив ли редактор).
  Команды: `refresh` (импорт изменённых файлов + Refresh; остальные строки выполнятся после перезагрузки кода),
  `reimport <путь>`, `invoke <Тип> <Метод> [аргументы]`, `shaders <имя>…`, `console`, `clear`, `menu <путь>`, `play`, `stop`, `save`.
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
- `Tools/ApiTest.cs` — автотесты публичного API растения (создание, возраст, состояние, события, повторяемость формы,
  все виды): в Play Mode `invoke PFDev.ApiTest Run` → `result.log`. Кадры гонит сам (`EditorApplication.Step`).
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
