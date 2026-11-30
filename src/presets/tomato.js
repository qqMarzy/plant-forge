import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

export default {
  format: FORMAT, id: 'tomato', name: 'Томат',
  about: 'Сложные листья (ось + листочки), кисти жёлтых цветков, плоды краснеют при созревании',
  root: part('axis', 'Стебель', 'to-stem', {
    length: { v: 1.45, var: 0.04 }, internodes: 9, spacing: 0.3, thickness: 0.03, tip: 0.45, flare: 0.25, swell: 0.18,
    curvature: { v: 20, var: 0.06 }, gravity: 0.1, wobble: 5, nod: 14, delay: 0, duration: 5,
    colorBase: '#7c8a50', color: '#8ea062', colorYoung: '#a9b872', sway: 0.4,
  }, [
    part('axis', 'Сложные листья', 'to-rachis', {
      attach: 'nodes', from: 0.06, to: 0.95, perNode: 1, turn: 137.5, jitter: 14, angle: { v: 58, var: 0.05 },
      length: { v: 0.55, var: 0.05, curve: [[0, 0.75], [0.4, 1], [1, 0.55]] }, internodes: 5, spacing: 0, thickness: 0.008, tip: 0.5,
      curvature: { v: 22, var: 0.05 }, gravity: -0.35, nod: 22, swell: 0, delay: 0.15, duration: 1.6,
      colorBase: '#8ea062', color: '#8ea062', colorYoung: '#a9b872', sway: 0.5,
    }, [
      part('leaf', 'Листочки', 'to-leaflet', {
        attach: 'nodes', from: 0.1, to: 1, perNode: 2, randomTurn: false, phase: 90, turn: 0, jitter: 10, angle: { v: 70, var: 0.05 },
        length: { v: 0.22, var: 0.04, curve: [[0, 0.7], [1, 1]] }, width: 0.45, widest: 0.38, pointy: 0.5,
        petiole: 0.08, petioleWidth: 0.004, thickness: 0.03, fold: 0.2, droop: { v: 25, var: 0.05 }, curl: 0.1, wave: 0.4,
        delay: 0.05, duration: 1.2, irregular: 0.6, color: '#6b7f4f', colorLight: '#a3b27c',
      }),
      part('leaf', 'Верхний листочек', 'to-tipleaf', {
        attach: 'tip', count: 1, angle: 0, length: { v: 0.24, var: 0.04 }, width: 0.45, widest: 0.38, pointy: 0.55,
        petiole: 0.1, petioleWidth: 0.004, thickness: 0.03, fold: 0.2, droop: 30, wave: 0.4, delay: 0.1, duration: 1.2,
        irregular: 0.6, color: '#6b7f4f', colorLight: '#a3b27c',
      }),
    ]),
    part('axis', 'Кисти', 'to-truss', {
      attach: 'nodes', from: 0.3, to: 0.9, perNode: 1, turn: 137.5, skip: 0.2, angle: { v: 60, var: 0.05 },
      length: { v: 0.17, var: 0.05 }, internodes: 4, spacing: 0, thickness: 0.006, tip: 0.6, curvature: 30, gravity: -0.3,
      nod: 12, swell: 0, delay: 1.2, duration: 1.0, colorBase: '#8ea062', color: '#8ea062', sway: 0.6,
    }, [
      part('flower', 'Цветки', 'to-flower', {
        attach: 'along', from: 0.15, to: 1, count: 6, turn: 137.5, angle: { v: 55, var: 0.05 }, stagger: 0.35,
        size: 0.034, petals: 5, layers: 1, width: 0.32, widest: 0.55, round: 0.2, open: 112, cup: 0, curl: 25, ruffle: 0.05,
        center: 0.008, centerHeight: 2, sepals: 5, sepalSize: 0.9, delay: 0.2, bud: 0.8, bloom: 0.8, wither: 1.0,
        petalBase: '#e0bd45', petal: '#ecd062', petalTip: '#f4e18e', centerColor: '#e6c34a', sepalColor: '#7f9256', irregular: 0.5,
      }, [
        part('fruit', 'Томат', 'to-fruit', {
          attach: 'center', count: 1, angle: 0, stagger: 0,
          size: { v: 0.05, var: 0.05 }, elong: 0.85, lobes: 5, lobeDepth: 0.07, point: 0, dent: 0.45, stalk: 0.004, hang: 0.9,
          calyx: 0, delay: 0.3, duration: 4, ripenDelay: 3.5, ripen: 2.5,
          unripe: '#7e9a52', ripe: '#c8463a', stalkColor: '#7f9256', irregular: 0.4,
        }),
      ]),
    ]),
  ]),
};
