// быстрая проверка ядра: нет NaN, индексы в пределах, скорость
import { compileSpecies, buildMesh, MeshBuilder } from '../src/core/index.js';
const names = process.argv.slice(2);
const mods = names.length ? names : ['wildflower'];
for (const name of mods) {
  const sp = (await import(`../src/presets/${name}.js`)).default;
  const B = new MeshBuilder();
  let worst = [0, 0, 0], days = 0;
  for (let seed = 1; seed <= 60; seed++) {
    const inst = compileSpecies(sp, seed * 7919);
    days = Math.max(days, inst.days);
    for (const f of [0, 0.01, 0.03, 0.08, 0.2, 0.4, 0.6, 0.8, 0.95, 1, 1.3]) for (const lod of [0, 1, 2]) {
      buildMesh(inst, inst.days * f, { lod, builder: B });
      for (const arr of [B.positions, B.normals, B.colors, B.flex]) for (const x of arr) if (!isFinite(x)) { console.log(name, 'NaN', seed, f, lod); process.exit(1); }
      const nv = B.vc;
      for (const i of B.indices) if (i >= nv || i < 0) { console.log(name, 'bad index', seed, f, lod); process.exit(1); }
      worst[lod] = Math.max(worst[lod], B.tris);
    }
  }
  const inst = compileSpecies(sp, 42);
  const times = [];
  for (const lod of [0, 1, 2]) {
    const t = performance.now(); for (let i = 0; i < 30; i++) buildMesh(inst, inst.days, { lod, builder: B });
    times.push(((performance.now() - t) / 30).toFixed(2) + 'ms/' + (B.tris / 1000).toFixed(1) + 'k');
  }
  const tc = performance.now(); for (let i = 0; i < 30; i++) compileSpecies(sp, i); const ct = ((performance.now() - tc) / 30).toFixed(2);
  console.log(`${name}: ok · дней ${days.toFixed(1)} · органов ${inst.organs} · компиляция ${ct}ms · сборка ${times.join('  ')} · макс треуг ${worst.map(w => (w / 1000).toFixed(1) + 'k').join('/')}`);
}
