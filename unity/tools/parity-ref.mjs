// Эталон для сверки C#-ядра с JS: те же виды, зёрна, возраст и уровни → число
// треугольников, вершин и контрольные суммы всех атрибутов (во float32, как в
// вершинном буфере Unity). Запуск: node unity/tools/parity-ref.mjs > parity-ref.json
import { compileSpecies, buildMesh, measurePlant, plantSize } from '../../src/core/index.js';
import { PRESETS } from '../../src/presets/index.js';

const f = Math.fround;
const WALL_Z = -0.18;
const SEEDS = [7, 42], FRACS = [0.15, 0.4, 0.75, 1];

function sums(B) {
  const P = B.positions, N = B.normals, C = B.colors, U = B.uvs, F = B.flex, S = B.shapes, S2 = B.shapes2;
  const vc = P.length / 3;
  let cpos = 0, cnrm = 0, ccol = 0, cuv = 0, cflex = 0, csh = 0, csh2 = 0;
  for (let i = 0; i < vc; i++) {
    cpos += f(P[i * 3]) + 2 * f(P[i * 3 + 1]) + 3 * f(P[i * 3 + 2]);
    cnrm += f(N[i * 3]) + 2 * f(N[i * 3 + 1]) + 3 * f(N[i * 3 + 2]);
    ccol += f(C[i * 3]) + 2 * f(C[i * 3 + 1]) + 3 * f(C[i * 3 + 2]);
    cuv += f(U[i * 4]) + 2 * f(U[i * 4 + 1]) + 3 * f(U[i * 4 + 2]) + 4 * f(U[i * 4 + 3]);
    cflex += f(F[i * 3]) + 2 * f(F[i * 3 + 1]) + 3 * f(F[i * 3 + 2]);
    csh += f(S[i * 4]) + 2 * f(S[i * 4 + 1]) + 3 * f(S[i * 4 + 2]) + 4 * f(S[i * 4 + 3]);
    csh2 += f(S2[i * 4]) + 2 * f(S2[i * 4 + 1]) + 3 * f(S2[i * 4 + 2]) + 4 * f(S2[i * 4 + 3]);
  }
  let cidx = 0;
  const all = B.indices.concat(B.indicesImp);
  for (let i = 0; i < all.length; i++) cidx += all[i] * ((i % 13) + 1);
  return { vc, tris: B.tris, ni: B.indices.length, nimp: B.indicesImp.length, cpos, cnrm, ccol, cuv, cflex, csh, csh2, cidx };
}

const out = { species: {}, cases: [] };
for (const sp of PRESETS) {
  out.species[sp.id] = sp;
  const climbs = JSON.stringify(sp).includes('"climb":1');
  for (const seed of SEEDS) {
    const inst = compileSpecies(sp, seed);
    for (const frac of FRACS) {
      for (const wall of climbs ? [false, true] : [false]) {
        const env = wall ? { wall: { z: WALL_Z } } : null;
        const age = inst.days * frac;
        const b = measurePlant(inst, age, env), size = plantSize(b);
        const lods = [];
        for (let lod = 0; lod < 4; lod++) lods.push(sums(buildMesh(inst, age, { lod, size, env })));
        out.cases.push({ id: sp.id, seed, frac, wall, days: inst.days, organs: inst.organs, size, min: b.min, max: b.max, lods });
      }
    }
  }
}
process.stdout.write(JSON.stringify(out));
