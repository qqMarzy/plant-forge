// Сколько треугольников у отдельных органов одной части: node tools/organ-hist.mjs tomato "Листочки" 0
import { compileSpecies, buildMesh, walkParts } from '../src/core/index.js';
const name = process.argv[2], partName = process.argv[3], lod = +(process.argv[4] || 0);
const sp = (await import(`../src/presets/${name}.js`)).default;
const inst = compileSpecies(sp, 7);
let pidx = -1;
walkParts(sp.root, p => { if (p.name === partName) pidx = inst.partIndex[p.id]; });
const B = buildMesh(inst, inst.days, { lod });
// число треугольников по «органам»: соседние треугольники одной части с одним видом считаем подряд
const KN = ['solid', 'blade', 'sprite', 'ribbon', 'card'];
const runs = []; let cur = null;
for (let t = 0; t < B.indices.length; t += 3) {
  const v = B.indices[t]; if (B.flex[v * 3 + 2] !== pidx) { cur = null; continue; }
  const k = KN[B.uvs[v * 4 + 2]], rnd = B.uvs[v * 4 + 3].toFixed(4);
  if (!cur || cur.k !== k || cur.rnd !== rnd) { cur = { k, rnd, n: 0 }; runs.push(cur); }
  cur.n++;
}
const hist = {};
for (const r of runs) hist[r.k + ':' + r.n] = (hist[r.k + ':' + r.n] || 0) + 1;
console.log(partName, 'runs', runs.length, Object.entries(hist).sort((a, b) => b[1] - a[1]).slice(0, 12).map(([k, v]) => `${k}×${v}`).join('  '));
