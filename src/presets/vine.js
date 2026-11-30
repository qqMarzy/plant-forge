import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Лоза без опоры: поднимается, валится под своим весом и стелется по полу
// (ось не уходит под землю — пол её останавливает), ветвится побегами.
// Сердцевидные листья на длинных черешках, усики-пружинки, цветки-граммофоны.
// Опоры (подставки игрока, стены и предметы) — следующий шаг.
const leaves = id => part('leaf', 'Листья', id, {
  attach: 'nodes', from: 0.02, to: 1, perNode: 1, turn: 180, angle: { v: 62, var: 0.06 },
  length: { v: 0.24, var: 0.15, curve: [[0, 0.75], [0.6, 1], [1, 0.55]] }, width: 0.56, widest: 0.32, pointy: 0.55,
  petiole: 0.36, petioleWidth: 0.002, thickness: 0.04, fold: 0.12, droop: { v: 38, var: 0.1 }, curl: 0.04, wave: 0.2,
  heart: 0.65, veins: 0.75, delay: 0.1, duration: 2.2, irregular: 0.6,
  color: '#4f6e3a', colorLight: '#86a35e', colorYoung: '#93ad5b', sway: 0.85,
});
const tendrils = id => part('axis', 'Усики', id, {
  attach: 'nodes', from: 0.1, to: 1, perNode: 1, turn: 180, skip: 0.45, angle: { v: 55, var: 0.08 },
  length: { v: 0.13, var: 0.2 }, internodes: 8, spacing: 0, thickness: 0.0013, tip: 0.5, swell: 0, cap: 0.3,
  curvature: 20, coil: 600, helix: 300, gravity: 0, wobble: 6, nod: 0, delay: 0.3, duration: 1.4,
  colorBase: '#7d9a52', color: '#8aa65a', colorYoung: '#a5bd6a', sway: 0.9,
});
const flowers = id => part('flower', 'Цветки', id, {
  attach: 'nodes', from: 0.3, to: 0.92, perNode: 1, skip: 0.72, turn: 180, angle: { v: 50, var: 0.06 },
  size: { v: 0.05, var: 0.1 }, petals: 5, layers: 1, width: 0.85, widest: 0.75, round: 0.9, open: 64, cup: 0.65,
  curl: 16, ruffle: 0.25, center: 0.007, centerHeight: 0.5, sepals: 5, sepalSize: 0.3, stalk: 0.05,
  delay: 0.6, bud: 1.2, bloom: 1.0, wither: 2.5, veins: 0.5,
  petalBase: '#f6f1e8', petal: '#8f76c9', petalTip: '#7a63bb', centerColor: '#efe3b0', sepalColor: '#6f8a48',
  irregular: 0.4, sway: 0.6,
});

export default {
  format: FORMAT, id: 'vine', name: 'Лоза',
  about: 'Длинная вьющаяся лоза без опоры: падает и стелется по полу, ветвится; сердцевидные листья, усики-пружинки, цветки-граммофоны',
  root: part('axis', 'Лоза', 'vn-main', {
    length: 4.5, internodes: 36, spacing: 0, thickness: 0.0065, tip: 0.5, swell: 0.3, cap: 0.3,
    curvature: { v: 35, var: 0.1 }, gravity: -1, wobble: 22, nod: 34, delay: 0, duration: 18,
    colorBase: '#6f7a45', color: '#7f9150', colorYoung: '#9fb565', sway: 0.5,
  }, [
    leaves('vn-lf'), tendrils('vn-td'), flowers('vn-fl'),
    part('axis', 'Побеги', 'vn-br', {
      attach: 'nodes', from: 0.08, to: 0.8, perNode: 1, skip: 0.7, turn: 180, angle: { v: 60, var: 0.06 },
      length: { v: 1.8, var: 0.25 }, internodes: 16, spacing: 0, thickness: 0.005, tip: 0.5, swell: 0.3, cap: 0.3,
      curvature: { v: 40, var: 0.1 }, gravity: -0.8, wobble: 22, nod: 34, delay: 0.5, duration: 9,
      colorBase: '#728048', color: '#7f9150', colorYoung: '#9fb565', sway: 0.55,
    }, [leaves('vn-blf'), tendrils('vn-btd'), flowers('vn-bfl')]),
  ]),
};
