import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

export default {
  format: FORMAT, id: 'succulent', name: 'Эхеверия',
  about: 'Розетка мясистых листьев: та же ось, только очень короткая, и толстые листья в узлах',
  root: part('axis', 'Укороченный стебель', 'su-stem', {
    length: 0.09, internodes: 32, spacing: 0, thickness: 0.03, tip: 0.6, cap: 0.6, swell: 0,
    curvature: 3, wobble: 0.8, nod: 0, delay: 0, duration: 7,
    colorBase: '#7f8f7a', color: '#8fa598', colorYoung: '#a9c0a5', sway: 0,
  }, [
    part('leaf', 'Листья розетки', 'su-leaf', {
      attach: 'nodes', from: 0, to: 1, perNode: 1, turn: 137.5, jitter: 6,
      angle: { v: 74, curve: [[0, 1.15], [0.45, 0.9], [1, 0.28]] },
      length: { v: 0.16, var: 0.15, curve: [[0, 0.95], [0.4, 1], [1, 0.4]] }, width: 0.42, widest: 0.64, pointy: 0.78,
      petiole: 0, thickness: 0.24, fold: 0.32, droop: { v: -20, var: 0.03 }, curl: 0, wave: 0,
      delay: 0, duration: 2.4, irregular: 0.35, color: '#8ea798', colorLight: '#c4d3c6', colorYoung: '#a9c1a6',
      tipColor: '#bf7a86', tipAmount: 0.3, sway: 0.08,
    }),
  ]),
};
