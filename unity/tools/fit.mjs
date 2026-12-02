// node fit.mjs in.plant out.plant h|w target [all|axis|organs|names:Часть,Часть]
// Подогнать вид под высоту (h) или ширину (w) взрослого: масштабируются размеры в метрах
// (all — все, axis — только длины осей, organs — листья/цветки/плоды/колючки,
//  names:… — только длины осей с такими именами). Замер — ядро JS (= C# в режиме замера), зёрна 1–4.
import fs from 'fs';
import { compileSpecies, measurePlant } from '../../src/core/index.js';
import { paramDefs, walkParts } from '../../src/core/schema.js';
const [inF, outF, mode, targetS, scope = 'all'] = process.argv.slice(2);
const target = +targetS;
const src = JSON.parse(fs.readFileSync(inF, 'utf8'));
const r4 = v => v === 0 ? 0 : +v.toPrecision(4);
function scaled(k) {
  const s = JSON.parse(JSON.stringify(src));
  walkParts(s.root, (p, parent) => {
    const pr = p.params || (p.params = {});
    for (const d of paramDefs(p.type, !parent)) {
      if (d.unit !== 'м') continue;
      if (scope === 'axis' && !(p.type === 'axis' && d.key === 'length')) continue;
      if (scope.startsWith('names:') && !(p.type === 'axis' && d.key === 'length' && scope.slice(6).split(',').includes(p.name))) continue;
      if (scope === 'organs' && p.type === 'axis') continue;
      const v = pr[d.key];
      if (v === undefined) continue;
      if (typeof v === 'number') pr[d.key] = r4(v * k);
      else if (v && typeof v.v === 'number') v.v = r4(v.v * k);
    }
  });
  return s;
}
function measure(s) {
  const env = s.id === 'vine' ? { wall: { z: -0.18 } } : null;
  let h = 0, w = 0;
  for (const seed of [1, 2, 3, 4]) {
    const inst = compileSpecies(s, seed);
    const b = measurePlant(inst, inst.days, env);
    h += b.max[1]; w += Math.max(b.max[0] - b.min[0], b.max[2] - b.min[2]);
  }
  return { h: h / 4, w: w / 4 };
}
let k = 1, m = measure(src);
const m0 = m;
for (let it = 0; it < 8; it++) {
  const cur = mode === 'w' ? m.w : m.h;
  const r = target / cur;
  if (Math.abs(r - 1) < 0.003) break;
  k *= Math.pow(r, scope === 'all' ? 1 : 1.15);
  m = measure(scaled(k));
}
const out = scaled(k);
fs.writeFileSync(outF, JSON.stringify(out, null, 2) + '\n');
console.log(`${outF.split('/').pop()}: k=${k.toFixed(3)} (${scope})  h ${m0.h.toFixed(2)}→${m.h.toFixed(2)}  w ${m0.w.toFixed(2)}→${m.w.toFixed(2)}`);
