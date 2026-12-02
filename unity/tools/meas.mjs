// node meas.mjs file.plant... — средние высота/ширина взрослого растения (зёрна 1..4), у плюща — со стеной
import fs from 'fs';
import { compileSpecies, measurePlant } from '../../src/core/index.js';
for (const f of process.argv.slice(2)) {
  const sp = JSON.parse(fs.readFileSync(f, 'utf8'));
  const env = sp.id === 'vine' ? { wall: { z: -0.18 } } : null;
  let h = 0, w = 0, d = 0, organs = 0, days = 0;
  const seeds = [1, 2, 3, 4];
  for (const s of seeds) {
    const inst = compileSpecies(sp, s);
    const b = measurePlant(inst, inst.days, env);
    h += b.max[1]; w += Math.max(b.max[0] - b.min[0], b.max[2] - b.min[2]); d += b.max[2] - b.min[2];
    organs += inst.organs; days += inst.days;
  }
  const n = seeds.length;
  console.log(JSON.stringify({ file: f.split('/').pop(), h: +(h / n).toFixed(3), w: +(w / n).toFixed(3), depth: +(d / n).toFixed(3), organs: Math.round(organs / n), days: +(days / n).toFixed(1) }));
}
