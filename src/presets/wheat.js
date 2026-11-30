import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

export default {
  format: FORMAT, id: 'wheat', name: 'Злак',
  about: 'Пучок узких листьев из основания и стебли с колосьями, которые желтеют при созревании',
  root: part('axis', 'Корневая шейка', 'wh-root', {
    length: 0.03, internodes: 1, thickness: 0.016, tip: 0.8, cap: 0.6, delay: 0, duration: 0.4, curvature: 0, nod: 0,
    colorBase: '#8c8458', color: '#8f9a5e', colorYoung: '#a9b872', sway: 0,
  }, [
    part('leaf', 'Листья', 'wh-leaf', {
      attach: 'base', count: 14, turn: 137.5, stagger: 0.35, jitter: 20,
      angle: { v: 20, var: 0.06, curve: [[0, 1.6], [1, 0.55]] },
      length: { v: 0.78, var: 0.06, curve: [[0, 0.6], [0.5, 1], [1, 0.9]] }, width: 0.045, widest: 0.3, pointy: 0.95,
      petiole: 0, thickness: 0.07, fold: 0.38, droop: { v: 70, var: 0.08 }, curl: 0, wave: 0.04,
      delay: 0.1, duration: 2.2, irregular: 0.75, color: '#7d8c4f', colorLight: '#a7b277', colorYoung: '#a9b872', sway: 0.9,
    }),
    part('axis', 'Стебли', 'wh-culm', {
      attach: 'base', count: 4, turn: 137.5, stagger: 0.7, jitter: 25, angle: { v: 9, var: 0.03 },
      length: { v: 1.2, var: 0.06 }, internodes: 4, spacing: -0.3, thickness: 0.012, tip: 0.65, swell: 0.25,
      curvature: { v: 12, var: 0.05 }, nod: 10, delay: { v: 2.5, var: 0.01 }, duration: 3.6,
      colorBase: '#9aa366', color: '#a3aa6a', colorYoung: '#b5bd78', sway: 0.85,
    }, [
      part('leaf', 'Листья стебля', 'wh-cleaf', {
        attach: 'nodes', from: 0.1, to: 0.7, perNode: 1, turn: 180, angle: { v: 22, var: 0.05 },
        length: { v: 0.4, var: 0.06 }, width: 0.06, widest: 0.25, pointy: 0.95, petiole: 0, thickness: 0.07, fold: 0.35,
        droop: { v: 55, var: 0.08 }, delay: 0.1, duration: 1.4, irregular: 0.7, color: '#829154', colorLight: '#aab57c', sway: 0.9,
      }),
      part('fruit', 'Зёрна колоса', 'wh-grain', {
        attach: 'along', from: 0.84, to: 1, count: 24, turn: 180, jitter: 8, stagger: 0.02, angle: { v: 24, var: 0.04 },
        size: { v: 0.0085, curve: [[0, 0.85], [0.6, 1], [1, 0.7]] }, elong: 1.9, lobes: 0, point: 0.65, dent: 0, stalk: 0, hang: 0,
        calyx: 2, calyxSize: 1.1, delay: 0.3, duration: 1.6, ripenDelay: 1.6, ripen: 3,
        unripe: '#a3b267', ripe: '#d9b564', stalkColor: '#b3b06c', irregular: 0.4, sway: 0.3,
      }),
      part('spines', 'Ости', 'wh-awn', {
        attach: 'along', from: 0.84, to: 1, count: 24, turn: 180, stagger: 0.02, angle: 18, jitter: 8, onRibs: false,
        perCluster: 1, length: { v: 0.075, curve: [[0, 0.8], [1, 1]] }, thickness: 0.0009, spread: 0, areole: 0,
        delay: 0.6, duration: 1.4, color: '#c3c088', tipColor: '#e0cf94',
      }),
    ]),
  ]),
};
