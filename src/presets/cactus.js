import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

export default {
  format: FORMAT, id: 'cactus', name: 'Кактус',
  about: 'Толстая ось с рёбрами, пучки колючек по рёбрам и цветки на макушке',
  root: part('axis', 'Тело', 'ca-body', {
    length: 0.55, internodes: 6, spacing: 0, thickness: 0.17, tip: 0.9,
    profile: [[0, 0.82], [0.25, 1], [0.7, 0.97], [1, 0.78]], ribs: 13, ribDepth: 0.16, cap: 0.55, swell: 0,
    curvature: 4, wobble: 1, nod: 0, delay: 0, duration: 12,
    colorBase: '#6f8a63', color: '#7f9c6d', colorYoung: '#a5bb7f', sway: 0,
  }, [
    part('spines', 'Колючки', 'ca-spines', {
      attach: 'along', from: 0.04, to: 0.97, count: 9, onRibs: true, angle: 90, jitter: 4, stagger: 0,
      perCluster: 6, length: { v: 0.032, var: 0.02 }, thickness: 0.0012, spread: 42, areole: 0.55,
      delay: 0.3, duration: 1.2, color: '#efe3c8', tipColor: '#8c6c4c', areoleColor: '#f4eee4',
    }),
    part('flower', 'Цветки', 'ca-flower', {
      attach: 'tip', count: 3, angle: { v: 34, var: 0.04 }, jitter: 25, stagger: 0.9,
      size: { v: 0.085, var: 0.01 }, petals: 14, layers: 2, width: 0.3, widest: 0.6, round: 0.35, open: { v: 52, var: 0.04 },
      cup: 0.35, curl: 16, ruffle: 0.1, center: 0.018, centerHeight: 1.1, sepals: 0, bud: 2, bloom: 1.5, delay: 2,
      petalBase: '#c96c82', petal: '#e293a6', petalTip: '#f2c2cd', centerColor: '#f0d27a', sepalColor: '#8fa46f', irregular: 0.5,
    }),
  ]),
};
