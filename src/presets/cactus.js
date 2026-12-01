import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Ребристый кактус с детками по бокам. Цветки сидят на макушке на трубке,
// покрытой чешуйками, бутон обёрнут розово-зелёными чашелистиками.
const spines = (id, count) => part('spines', 'Колючки', id, {
  attach: 'along', from: 0.04, to: 0.97, count, onRibs: true, angle: 90, jitter: 4, stagger: 0,
  perCluster: 6, length: { v: 0.032, var: 0.25 }, thickness: 0.0012, spread: 42, areole: 0.55,
  delay: 0.3, duration: 1.2, color: '#efe3c8', tipColor: '#8c6c4c', areoleColor: '#f4eee4',
});
const flowers = (id, place) => part('flower', 'Цветки', id, {
  ...place,
  petals: 14, layers: 2, width: 0.3, widest: 0.6, round: 0.35, open: { v: 52, var: 0.04 },
  cup: 0.35, curl: 16, ruffle: 0.1, center: 0.018, centerHeight: 1.1, tube: 0.42, sepals: 9, sepalSize: 0.5,
  bud: 2, bloom: 1.5, veins: 0.4,
  petalBase: '#c96c82', petal: '#e293a6', petalTip: '#f2c2cd', centerColor: '#f0d27a', sepalColor: '#8f9f68', irregular: 0.5,
});
const BODY = {
  ribDepth: 0.16, cap: 0.55, swell: 0, wobble: 1, nod: 0,
  colorBase: '#6f8a63', color: '#7f9c6d', colorYoung: '#a5bb7f', sway: 0,
};

export default {
  format: FORMAT, id: 'cactus', name: 'Кактус',
  about: 'Ребристое тело с детками по бокам, пучки колючек по рёбрам, цветки на чешуйчатых трубках на макушках',
  root: part('axis', 'Тело', 'ca-body', {
    ...BODY, length: 0.55, internodes: 6, spacing: 0, thickness: 0.17, tip: 0.9,
    profile: [[0, 0.82], [0.25, 1], [0.7, 0.97], [1, 0.78]], ribs: 13, curvature: 4, delay: 0, duration: 12,
  }, [
    spines('ca-spines', 9),
    flowers('ca-flower', { attach: 'tip', count: 3, angle: { v: 34, var: 0.04 }, jitter: 25, stagger: 0.9, size: { v: 0.085, var: 0.1 }, delay: 2 }),
    part('axis', 'Детки', 'ca-pup', {
      ...BODY, attach: 'along', from: 0.12, to: 0.45, count: 2, turn: 160, jitter: 35, angle: { v: 84, var: 0.04 },
      length: { v: 0.22, var: 0.3 }, internodes: 4, spacing: 0, thickness: { v: 0.075, var: 0.2 }, tip: 0.85, flare: 0.35,
      profile: [[0, 0.7], [0.3, 1], [1, 0.85]], ribs: 10, curvature: 8, gravity: 0.9, delay: { v: 3.5, var: 0.03 }, duration: 9,
    }, [
      spines('ca-pspines', 5),
      flowers('ca-pflower', { attach: 'tip', count: 1, angle: { v: 12, var: 0.05 }, size: { v: 0.07, var: 0.1 }, delay: 3 }),
    ]),
  ]),
};
