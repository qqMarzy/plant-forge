import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

const twigLeaf = {
  attach: 'along', from: 0.15, to: 1, count: 7, turn: 137.5, jitter: 20, angle: { v: 52, var: 0.06 },
  length: { v: 0.13, var: 0.04 }, width: 0.42, widest: 0.42, pointy: 0.55, petiole: 0.14, petioleWidth: 0.003,
  thickness: 0.035, fold: 0.18, droop: { v: 25, var: 0.06 }, curl: 0.05, wave: 0.15, delay: 0.25, duration: 1.2,
  irregular: 0.65, color: '#6f8656', colorLight: '#a8b986', colorYoung: '#a9b872', sway: 0.6,
};

export default {
  format: FORMAT, id: 'tree', name: 'Деревце',
  about: 'Ствол → ветви → веточки → листья: три уровня одной и той же оси',
  root: part('axis', 'Ствол', 'tr-trunk', {
    length: { v: 1.6, var: 0.03 }, internodes: 5, spacing: 0, thickness: 0.075, tip: 0.35, flare: 0.6, swell: 0.05,
    curvature: { v: 22, var: 0.08 }, gravity: 0.1, wobble: 6, nod: 6, delay: 0, duration: 6,
    colorBase: '#6e5a47', color: '#7d6a55', colorYoung: '#8f9c6c', sway: 0.12,
  }, [
    part('axis', 'Ветви', 'tr-branch', {
      attach: 'along', from: 0.38, to: 0.94, count: 7, turn: 137.5, jitter: 18,
      angle: { v: 56, var: 0.05, curve: [[0, 1.2], [1, 0.7]] },
      length: { v: 0.85, var: 0.05, curve: [[0, 1], [0.5, 0.85], [1, 0.45]] }, internodes: 4, spacing: 0, thickness: 0.036, tip: 0.3,
      curvature: { v: 25, var: 0.06 }, gravity: 0.25, wobble: 7, nod: 10, swell: 0.05, delay: { v: 0.6, var: 0.02 }, duration: 3.5,
      colorBase: '#76624e', color: '#7f6c56', colorYoung: '#8f9c6c', sway: 0.35,
    }, [
      part('axis', 'Веточки', 'tr-twig', {
        attach: 'along', from: 0.25, to: 1, count: 4, turn: 137.5, jitter: 20, angle: { v: 46, var: 0.06 },
        length: { v: 0.36, var: 0.06, curve: [[0, 1], [1, 0.6]] }, internodes: 3, spacing: 0, thickness: 0.014, tip: 0.4,
        curvature: { v: 25, var: 0.06 }, gravity: 0.2, wobble: 8, nod: 12, swell: 0, delay: { v: 0.4, var: 0.02 }, duration: 2,
        colorBase: '#7f6c56', color: '#86805f', colorYoung: '#9aa86f', sway: 0.5,
      }, [
        part('leaf', 'Листья веточек', 'tr-leaf', twigLeaf),
      ]),
      part('leaf', 'Листья ветвей', 'tr-bleaf', Object.assign({}, twigLeaf, { count: 5, from: 0.3 })),
    ]),
    part('leaf', 'Листья на макушке', 'tr-tleaf', Object.assign({}, twigLeaf, { count: 8, from: 0.8, to: 1, length: { v: 0.15, var: 0.04 } })),
  ]),
};
