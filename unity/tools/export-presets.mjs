// Встроенные виды веб-редактора → файлы .plant в пакете Unity.
// Запуск: node unity/tools/export-presets.mjs
import { writeFileSync, mkdirSync } from 'node:fs';
import { PRESETS } from '../../src/presets/index.js';

const dir = new URL('../com.qqmarzy.plantforge/Presets/', import.meta.url);
mkdirSync(dir, { recursive: true });
for (const sp of PRESETS) {
  writeFileSync(new URL(sp.name + '.plant', dir), JSON.stringify(sp, null, 2) + '\n');
  console.log(sp.name + '.plant');
}
