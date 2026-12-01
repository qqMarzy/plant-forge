import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Берёзка. Прямой ствол идёт до самой макушки, ветви ярусами, на концах
// веточек — пышные клубки листвы с просветами между ними (силуэт читается).
// Клубок — веточки-карточки шаром вокруг кончика: шейдер рисует на каждой по
// шесть листочков, а «тень внутри кроны» делает глубину клубков и кроны тёмной,
// верх и края — светлыми. Толщина осей — по правилу да Винчи.
const CLUMP = {
  cluster: 9, length: { v: 0.21, var: 0.2 }, width: 0.6, widest: 0.42, pointy: 0.6, petiole: 0.04, petioleWidth: 0.001,
  thickness: 0.03, fold: 0.15, droop: { v: 24, var: 0.12 }, curl: 0.04, wave: 0.15, twist: 25,
  teeth: 11, teethDepth: 0.2, veins: 0.45, shade: 0.75, delay: 0.1, duration: 1.4, irregular: 0.85,
  color: '#83a33f', colorLight: '#b5cc68', colorYoung: '#a8c25a', sway: 0.9,
};
const clump = (id, count) => part('leaf', 'Клубок листвы', id, {
  attach: 'tip', count, turn: 137.5, jitter: 30, angle: { v: 68, var: 0.28 }, ...CLUMP,
});
const BARK = { bark: 0.55, colorBase: '#d5cfc3', color: '#e3ded3', colorYoung: '#8f7f6a' };

export default {
  format: FORMAT, id: 'tree', name: 'Деревце',
  about: 'Берёзка: прямой ствол, ветви ярусами, пышные клубки листвы на концах веточек с просветами между ними. Ствол толще ровно на свои ветви',
  root: part('axis', 'Ствол', 'tr-trunk', {
    length: { v: 2.4, var: 0.05 }, internodes: 10, spacing: 0, thickness: 0.045, tip: 0.25, pipe: 1, flare: 0.45, swell: 0.02, cap: 0.3,
    curvature: { v: 9, var: 0.05 }, gravity: 0.12, wobble: 4, nod: 4, delay: 0, duration: 10,
    ...BARK, sway: 0.06,
  }, [
    part('axis', 'Ветви', 'tr-branch', {
      attach: 'along', from: 0.32, to: 0.96, count: 9, turn: 137.5, jitter: 20,
      angle: { v: 52, var: 0.04, curve: [[0, 1.2], [1, 0.62]] }, length: { v: 0.95, var: 0.2, curve: [[0, 0.95], [0.4, 1], [1, 0.38]] },
      internodes: 5, spacing: 0, thickness: 0.014, tip: 0.3, pipe: 1, flare: 0.5, swell: 0.02, cap: 0.3,
      curvature: { v: 26, var: 0.08 }, gravity: 0.22, wobble: 10, nod: 10, delay: 0.3, duration: 5,
      ...BARK, bark: 0.35, sway: 0.3,
    }, [
      part('axis', 'Веточки', 'tr-twig', {
        attach: 'along', from: 0.2, to: 0.92, count: 5, turn: 137.5, jitter: 25, angle: { v: 46, var: 0.05 },
        length: { v: 0.34, var: 0.2, curve: [[0, 1], [1, 0.7]] }, internodes: 3, spacing: 0, thickness: 0.0055, tip: 0.45, pipe: 1,
        flare: 0.3, swell: 0, cap: 0.3, curvature: { v: 20, var: 0.1 }, gravity: 0.3, wobble: 12, nod: 12, delay: 0.2, duration: 2,
        colorBase: '#9a8a74', color: '#8d7d68', colorYoung: '#93a05a', sway: 0.7,
      }, [clump('tr-tclump', 12)]),
      clump('tr-bclump', 15),
    ]),
    clump('tr-top', 18),
  ]),
};
