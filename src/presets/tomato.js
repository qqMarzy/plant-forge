import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Сложный лист томата: рахис, пары листочков с зубчатым морщинистым краем,
// крошечные листочки между ними и верхний листочек. id — приставка, чтобы
// один и тот же лист можно было повесить и на стебель, и на пасынок.
const compoundLeaf = (id, place, length) => part('axis', 'Сложный лист', id, {
  ...place, length, internodes: 4, spacing: 0, thickness: 0.0042, tip: 0.45, swell: 0, cap: 0.3,
  curvature: { v: 26, var: 0.1 }, gravity: -0.45, wobble: 6, nod: 26, delay: 0.1, duration: 1.8,
  colorBase: '#6f8748', color: '#6f8748', colorYoung: '#8fa45c', sway: 0.7,
}, [
  part('leaf', 'Листочки', id + '-lf', {
    attach: 'nodes', from: 0.2, to: 0.8, perNode: 2, randomTurn: false, phase: 90, turn: 0,
    angle: { v: 70, var: 0.08 }, length: { v: 0.17, var: 0.15, curve: [[0, 0.72], [1, 1]] },
    width: 0.4, widest: 0.38, pointy: 0.62, petiole: 0.1, petioleWidth: 0.0018, thickness: 0.03,
    fold: 0.16, droop: { v: 26, var: 0.15 }, curl: 0.06, wave: 0.42, twist: 10,
    teeth: 9, teethDepth: 0.28, lobes: 2, lobeDepth: 0.2, veins: 0.65,
    delay: 0.15, duration: 1.4, irregular: 0.6, color: '#5d7542', colorLight: '#93a86a', colorYoung: '#8ba35a', sway: 0.8,
  }),
  part('leaf', 'Мелкие листочки', id + '-sm', {
    attach: 'along', from: 0.32, to: 0.7, count: 3, turn: 180, angle: 78,
    length: { v: 0.035, var: 0.25 }, width: 0.4, widest: 0.4, pointy: 0.5, petiole: 0.05, petioleWidth: 0.0012,
    fold: 0.1, droop: 20, wave: 0.3, teeth: 5, teethDepth: 0.25, veins: 0.5,
    delay: 0.3, duration: 1.2, irregular: 0.6, color: '#5f7744', colorLight: '#95aa6c', sway: 0.8,
  }),
  part('leaf', 'Верхний листочек', id + '-tp', {
    attach: 'tip', count: 1, angle: 0, length: 0.16, width: 0.36, widest: 0.4, pointy: 0.6,
    petiole: 0.12, petioleWidth: 0.0018, fold: 0.15, droop: 30, curl: 0.05, wave: 0.4,
    teeth: 11, teethDepth: 0.28, lobes: 2, lobeDepth: 0.22, veins: 0.65,
    delay: 0.2, duration: 1.4, irregular: 0.5, color: '#5d7542', colorLight: '#93a86a', sway: 0.8,
  }),
]);

// Кисть: жёлтые звёздочки на цветоножках, из них — блестящие томаты;
// тонкая ось кисти прогибается под весом наливающихся плодов
const truss = id => part('axis', 'Кисть', id, {
  attach: 'nodes', from: 0.3, to: 0.92, perNode: 1, skip: 0.45, turn: 140, angle: { v: 72, var: 0.06 },
  length: 0.17, internodes: 4, spacing: 0, thickness: 0.0042, tip: 0.6, swell: 0, cap: 0.3,
  curvature: 30, gravity: -0.15, sag: 0.9, wobble: 8, nod: 10, delay: 0.6, duration: 1.2,
  colorBase: '#728a48', color: '#7d9150', colorYoung: '#9db065', sway: 0.6,
}, [
  part('flower', 'Цветки', id + '-fl', {
    attach: 'along', from: 0.05, to: 1, count: 6, turn: 137.5, angle: { v: 48, var: 0.06 }, stagger: 0.5,
    size: 0.024, petals: 5, layers: 1, width: 0.17, widest: 0.42, round: 0.1, open: { v: 118, var: 0.04 },
    cup: 0.05, curl: -12, ruffle: 0.1, center: 0.0055, centerHeight: 2, sepals: 5, sepalSize: 0.95, stalk: 0.02,
    delay: 0.2, bud: 1.0, bloom: 0.9, wither: 1.3, veins: 0.25,
    petalBase: '#e2b52f', petal: '#f2d24a', petalTip: '#f6df70', centerColor: '#d9a32a', sepalColor: '#6e8a46',
    irregular: 0.45, sway: 0.5,
  }, [
    part('fruit', 'Томат', id + '-fr', {
      attach: 'center', size: { v: 0.03, var: 0.15 }, elong: 0.86, lobes: 5, lobeDepth: 0.06, point: 0, dent: 0.4,
      stalk: 0.004, hang: 0.9, calyx: 0, gloss: 0.6, delay: 0.2, duration: 3.2, ripenDelay: 3.4, ripen: 2.4,
      unripe: '#7fa04e', ripe: '#d8442c', stalkColor: '#6e8a46', irregular: 0.5, sway: 0.2,
    }),
  ]),
]);

export default {
  format: FORMAT, id: 'tomato', name: 'Томат',
  about: 'Куст с пасынками: сложные зубчатые листья, кисти жёлтых цветков, блестящие плоды, под которыми прогибаются кисти',
  root: part('axis', 'Стебель', 'tm-stem', {
    length: 1.25, internodes: 11, spacing: 0.15, thickness: 0.02, tip: 0.45, flare: 0.25, swell: 0.22, cap: 0.3,
    curvature: { v: 16, var: 0.05 }, gravity: 0.2, wobble: 7, nod: 16, sag: 0.3,
    delay: 0, duration: 7, colorBase: '#6f7f45', color: '#7d9150', colorYoung: '#9db065', sway: 0.35,
  }, [
    part('leaf', 'Семядоли', 'tm-cot', {
      attach: 'nodes', from: 0, to: 0.05, perNode: 2, turn: 90, angle: 62, length: 0.05, width: 0.2, widest: 0.45,
      pointy: 0.6, petiole: 0.15, petioleWidth: 0.0018, droop: 20, veins: 0.3, delay: 0, duration: 0.8,
      color: '#7f9a52', colorLight: '#a9bc7d', sway: 0.6,
    }),
    compoundLeaf('tm-l', {
      attach: 'nodes', from: 0.06, to: 0.97, perNode: 1, turn: 137.5,
      angle: { v: 62, var: 0.06, curve: [[0, 1.2], [1, 0.75]] },
    }, { v: 0.55, var: 0.12, curve: [[0, 0.55], [0.35, 1], [1, 0.62]] }),
    truss('tm-t'),
    part('axis', 'Пасынки', 'tm-side', {
      attach: 'nodes', from: 0.15, to: 0.7, perNode: 1, skip: 0.35, turn: 137.5, angle: { v: 48, var: 0.06 },
      length: { v: 0.55, var: 0.15 }, internodes: 5, spacing: 0.1, thickness: 0.012, tip: 0.5, swell: 0.18, cap: 0.3,
      curvature: 20, gravity: 0.15, wobble: 8, nod: 14, sag: 0.3, delay: 1.5, duration: 4,
      colorBase: '#728a48', color: '#7d9150', colorYoung: '#9db065', sway: 0.45,
    }, [
      compoundLeaf('tm-sl', { attach: 'nodes', from: 0.15, to: 1, perNode: 1, turn: 137.5, angle: { v: 60, var: 0.06 } },
        { v: 0.32, var: 0.12, curve: [[0, 0.8], [1, 0.6]] }),
      truss('tm-st'),
    ]),
  ]),
};
