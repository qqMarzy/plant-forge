// README пакета (раздел «Управление из кода») → C#-файл, который тестовый проект Unity должен собрать без ошибок.
// node unity/tools/readme-snippets.mjs <README.md> <ReadmeSnippets.cs>
import { readFileSync, writeFileSync } from 'node:fs';

const [readme, out] = process.argv.slice(2);
const src = readFileSync(readme, 'utf8');
const part = src.slice(src.indexOf('## Управление из кода'), src.indexOf('## Графика сцены'));
const blocks = [...part.matchAll(/```csharp\n([\s\S]*?)```/g)].map(m => m[1]);
const lines = ['// Сгенерировано из README пакета (раздел «Управление из кода»): каждый пример должен компилироваться.',
  'using System.Collections.Generic;', 'using PlantForge;', 'using UnityEngine;', '', 'namespace PFDev.Readme', '{'];
let n = 0;
for (const b of blocks) {
  if (b.includes('class ')) { lines.push(b.split('\n').filter(l => !l.startsWith('using ')).join('\n').replace(/^\n+|\n+$/g, '')); continue; }
  n++;
  lines.push(`    class Snippet${n}`, '    {',
    '        void Run(GrowingPlant plant, float hours, Dictionary<string, PlantSpecies> mySpecies, Vector3 position, Quaternion rotation)',
    '        {', ...b.replace(/\n$/, '').split('\n').map(l => (l.trim() ? '            ' + l : '')), '        }', '    }');
}
lines.push('}');
writeFileSync(out, lines.join('\n') + '\n');
console.log(`${blocks.length} примеров → ${out}`);
