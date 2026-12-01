import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Полевой цветок — тот самый из демо, теперь собранный из общих частей
const flowerLook = {
  petals: 6, layers: 1, width: 0.56, widest: 0.65, round: 0.75, open: { v: 66, var: 0.04 }, cup: 0.28, curl: 10, ruffle: 0.2,
  center: 0.062, centerHeight: 0.55, sepals: 5, sepalSize: 0.42, bud: 1.1, bloom: 1.3,
  petalBase: '#c98b88', petal: '#dca7a1', petalTip: '#eccac2', centerColor: '#c99c50', sepalColor: '#8f9c6c', irregular: 0.5,
};

export default {
  format: FORMAT, id: 'wildflower', name: 'Полевой цветок',
  about: 'Стебель с листьями по спирали, боковые побеги, цветки на верхушках',
  root: part('axis', 'Стебель', 'wf-stem', {
    length: { v: 2.1, var: 0.12 }, internodes: 11, spacing: 0.6, thickness: 0.052, tip: 0.38, flare: 0.35, swell: 0.15,
    curvature: { v: 15, var: 0.06 }, gravity: 0, wobble: 4.5, nod: 13, delay: 0, duration: 4.4,
    colorBase: '#857f5e', color: '#8f9c6c', colorYoung: '#a9b872', sway: 0.5,
  }, [
    part('leaf', 'Семядоли', 'wf-cot', {
      attach: 'nodes', from: 0, to: 0.1, perNode: 2, turn: 90, angle: 68, jitter: 10,
      length: 0.17, width: 0.6, widest: 0.5, pointy: 0.1, petiole: 0.2, petioleWidth: 0.011, droop: 14, fold: 0.12, curl: 0,
      delay: 0, duration: 0.5, irregular: 0.4, color: '#7d8f5c',
    }),
    part('leaf', 'Листья', 'wf-leaf', {
      attach: 'nodes', from: 0.06, to: 0.9, perNode: 1, turn: 137.5, angle: { v: 57, var: 0.05 }, jitter: 14,
      length: { v: 0.82, var: 0.1, curve: [[0, 0.78], [0.45, 1], [1, 0.68]] }, width: 0.4, widest: 0.4, pointy: 0.5,
      petiole: 0.13, petioleWidth: 0.016, thickness: 0.03, fold: 0.14, droop: { v: 35, var: 0.05 }, curl: 0.05, wave: 0.12,
      delay: 0.15, duration: 1.4, irregular: 0.55,
    }),
    part('axis', 'Боковые побеги', 'wf-branch', {
      attach: 'nodes', from: 0.38, to: 0.9, perNode: 1, turn: 137.5, skip: 0.2, angle: { v: 40, var: 0.06 },
      length: { v: 0.72, var: 0.3, curve: [[0, 1.15], [1, 0.6]] }, internodes: 3, spacing: 0, thickness: 0.034, tip: 0.5, curvature: { v: 20, var: 0.05 },
      gravity: 0.25, nod: 11, swell: 0.12, delay: { v: 0.9, var: 0.02 }, duration: 2.0,
    }, [
      part('leaf', 'Листья побега', 'wf-bleaf', {
        attach: 'nodes', from: 0, to: 1, perNode: 1, turn: 180, angle: 50, length: { v: 0.46, var: 0.15 }, width: 0.4,
        petiole: 0.12, petioleWidth: 0.012, droop: 30, delay: 0.05, duration: 1.1, irregular: 0.55,
      }),
      part('flower', 'Цветок побега', 'wf-bflower', Object.assign({ attach: 'tip', count: 1, angle: 0, size: { v: 0.28, var: 0.07 }, delay: 0.25 }, flowerLook)),
    ]),
    part('flower', 'Цветок', 'wf-flower', Object.assign({ attach: 'tip', count: 1, angle: 0, size: { v: 0.4, var: 0.07 }, delay: 0.25 }, flowerLook)),
  ]),
};
