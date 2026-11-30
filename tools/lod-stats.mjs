// Треугольники и время сборки по уровням для всех примеров: node tools/lod-stats.mjs
import { compileSpecies, buildMesh, LODS, measurePlant, plantSize } from '../src/core/index.js';
import { PRESETS } from '../src/presets/index.js';
for (const sp of PRESETS) {
  const inst = compileSpecies(sp, 7);
  const age = inst.days;
  const size = plantSize(measurePlant(inst, age));
  const row = [];
  for (let l = 0; l < LODS.length; l++) {
    const t0 = performance.now();
    const B = buildMesh(inst, age, { lod: l, size });
    const ms = performance.now() - t0;
    let bad = 0;
    for (const v of B.positions) if (!isFinite(v)) bad++;
    for (const v of B.normals) if (!isFinite(v)) bad++;
    row.push(`L${l} ${String(B.tris).padStart(6)} (${ms.toFixed(1)}ms${bad ? ' NaN:' + bad : ''})`);
  }
  console.log(sp.id.padEnd(11), 'organs', String(inst.organs).padStart(4), 'size', size.toFixed(2), '|', row.join(' '));
}
