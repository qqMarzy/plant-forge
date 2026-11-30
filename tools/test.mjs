// быстрая проверка ядра: нет NaN, индексы в пределах, все уровни, скорость
//   node tools/test.mjs [вид ...]   (без аргументов — все примеры)
import { compileSpecies, buildMesh, MeshBuilder, LODS } from '../src/core/index.js';
import { PRESETS } from '../src/presets/index.js';
const names = process.argv.slice(2);
const list = names.length ? PRESETS.filter(p => names.includes(p.id)) : PRESETS;
const L = LODS.map((_, i) => i);
const fmt = n => n >= 1000 ? (n / 1000).toFixed(1) + 'k' : String(n);
let fail = false;
for (const sp of list) {
  const B = new MeshBuilder();
  let worst = L.map(() => 0), days = 0;
  for (let seed = 1; seed <= 24; seed++) {
    const inst = compileSpecies(sp, seed * 7919);
    days = Math.max(days, inst.days);
    for (const f of [0, 0.01, 0.03, 0.08, 0.2, 0.4, 0.6, 0.8, 0.95, 1, 1.3]) for (const lod of L) {
      buildMesh(inst, inst.days * f, { lod, builder: B });
      for (const arr of [B.positions, B.normals, B.colors, B.flex, B.uvs, B.shapes, B.shapes2]) {
        for (const x of arr) if (!isFinite(x)) { console.log(sp.id, 'NaN', seed, f, lod); fail = true; break; }
      }
      const nv = B.vc;
      for (const idx of [B.indices, B.indicesImp]) for (const i of idx) if (i >= nv || i < 0) { console.log(sp.id, 'bad index', seed, f, lod); fail = true; break; }
      worst[lod] = Math.max(worst[lod], B.tris);
    }
  }
  const inst = compileSpecies(sp, 42);
  const times = [];
  for (const lod of L) {
    const t = performance.now(); for (let i = 0; i < 10; i++) buildMesh(inst, inst.days, { lod, builder: B });
    times.push(((performance.now() - t) / 10).toFixed(1) + 'мс/' + fmt(B.tris));
  }
  const tc = performance.now(); for (let i = 0; i < 10; i++) compileSpecies(sp, i); const ct = ((performance.now() - tc) / 10).toFixed(1);
  console.log(`${sp.id}: ${fail ? 'ОШИБКА' : 'ok'} · дней ${days.toFixed(0)} · органов ${inst.organs} · компиляция ${ct}мс · сборка ${times.join('  ')} · макс ${worst.map(fmt).join('/')}`);
}
if (fail) process.exit(1);
