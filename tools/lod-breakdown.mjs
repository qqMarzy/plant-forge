// Разбивка треугольников по частям и видам поверхности: node tools/lod-breakdown.mjs [вид]
import { compileSpecies, buildMesh, measurePlant, plantSize, walkParts } from '../src/core/index.js';
import { PRESETS } from '../src/presets/index.js';
const KN = ['solid', 'blade', 'sprite', 'ribbon', 'card'];
const only = process.argv[2];
for (const sp of PRESETS) {
  if (only && sp.id !== only) continue;
  const inst = compileSpecies(sp, 7);
  const names = { 0: 'seed' };
  walkParts(sp.root, p => { names[inst.partIndex[p.id]] = p.name + '(' + p.type + ')'; });
  const size = plantSize(measurePlant(inst, inst.days));
  for (let l = 0; l < 4; l++) {
    const B = buildMesh(inst, inst.days, { lod: l, size });
    const per = {};
    for (let t = 0; t < B.indices.length; t += 3) {
      const v = B.indices[t];
      const key = names[B.flex[v * 3 + 2]] + ':' + KN[B.uvs[v * 4 + 2]];
      per[key] = (per[key] || 0) + 1;
    }
    console.log(`${sp.id} L${l} tris ${B.tris} pxm ${B.pxm.toFixed(0)}  ` + Object.entries(per).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k}=${v}`).join('  '));
  }
}
