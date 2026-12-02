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
