import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Виноградная лоза. Со стеной-опорой (настройки просмотра → «Стена-опора»)
// штамб поднимается по стене, рукава расходятся вширь, побеги с крупными
// листьями закрывают стену, грозди свисают. Без опоры лоза стелется по полу.
// Каждая ягода — эллипсоид на двух треугольниках; вдали грозди и листья
// сливаются в карточки.
const leaves = id => part('leaf', 'Листья', id, {
  attach: 'nodes', from: 0.02, to: 1, perNode: 1, turn: 180, angle: { v: 70, var: 0.06 },
  length: { v: 0.4, var: 0.15, curve: [[0, 0.85], [0.5, 1], [1, 0.55]] }, width: 0.64, widest: 0.42, pointy: 0.35,
  petiole: 0.34, petioleWidth: 0.0024, thickness: 0.04, fold: 0.1, droop: { v: 32, var: 0.12 }, curl: 0.05, wave: 0.25,
  heart: 0.75, lobes: 2, lobeDepth: 0.3, teeth: 12, teethDepth: 0.22, veins: 0.7, shade: 0.6,
  delay: 0.1, duration: 2.4, irregular: 0.6, color: '#557a37', colorLight: '#8eae5c', colorYoung: '#a3b860', sway: 0.85,
});
const tendrils = id => part('axis', 'Усики', id, {
  attach: 'nodes', from: 0.15, to: 1, perNode: 1, turn: 180, skip: 0.7, angle: { v: 55, var: 0.08 },
  length: { v: 0.12, var: 0.2 }, internodes: 8, spacing: 0, thickness: 0.0014, tip: 0.5, swell: 0, cap: 0.3,
  curvature: 20, coil: 600, helix: 300, gravity: 0, wobble: 6, nod: 0, delay: 0.3, duration: 1.4,
  colorBase: '#7d9a52', color: '#8aa65a', colorYoung: '#a5bd6a', sway: 0.9,
});
const bunches = (id, skip) => part('axis', 'Грозди', id, {
  attach: 'nodes', from: 0.15, to: 0.45, perNode: 1, skip, turn: 180, angle: { v: 70, var: 0.05 },
  length: { v: 0.22, var: 0.2 }, internodes: 4, spacing: 0, thickness: 0.0035, tip: 0.5, swell: 0, cap: 0.3,
  curvature: 10, gravity: -1, sag: 0.8, wobble: 6, nod: 0, delay: 0.8, duration: 1.5,
  colorBase: '#7b8c4c', color: '#7b8c4c', colorYoung: '#93a35a', sway: 0.4,
}, [
  part('fruit', 'Ягоды', id + '-b', {
    attach: 'along', from: 0.08, to: 1, count: 34, turn: 137.5, jitter: 20, angle: { v: 62, var: 0.08 },
    size: { v: 0.0105, var: 0.15, curve: [[0, 1.15], [0.6, 1], [1, 0.62]] }, elong: 1.08, lobes: 0, point: 0, dent: 0.1,
    stalk: 0.008, hang: 0.4, calyx: 0, gloss: 0.55, delay: 0.3, duration: 3.5, ripenDelay: 3.5, ripen: 2.5,
    unripe: '#9fb862', ripe: '#4d2f5f', stalkColor: '#7b8c4c', irregular: 0.5, sway: 0.3,
  }),
]);
// побеги года: тянутся к свету, несут листья, усики и грозди
const shoots = (id, name, extra) => part('axis', name, id, {
  attach: 'nodes', perNode: 1, turn: 180, angle: { v: 50, var: 0.1 }, length: { v: 0.72, var: 0.25 }, internodes: 5,
  spacing: 0, thickness: 0.0055, tip: 0.5, swell: 0.3, cap: 0.3, climb: 0.85, gravity: 0.5,
  curvature: { v: 25, var: 0.1 }, wobble: 12, nod: 26, bark: 0.1, delay: { v: 0.4, var: 0.02 }, duration: 4, sway: 0.6,
  colorBase: '#7d7552', color: '#7d8350', colorYoung: '#9fb565', ...extra,
}, [leaves(id + '-lf'), tendrils(id + '-td'), bunches(id + '-gr', 0.72)]);
const WOOD = {
  spacing: 0, swell: 0.25, cap: 0.3, climb: 0.9, curvature: { v: 18, var: 0.1 }, wobble: 9, nod: 10, pipe: 0.8,
  bark: 0.45, colorBase: '#6b5a44', color: '#76674d', colorYoung: '#8c8a5a',
};

export default {
  format: FORMAT, id: 'vine', name: 'Виноградная лоза',
  about: 'Стенка винограда: штамб, рукава вширь, побеги с крупными лопастными листьями, усики и грозди. Без опоры стелется по полу',
  root: part('axis', 'Штамб', 'vn-main', {
    ...WOOD, length: 1.5, internodes: 10, thickness: 0.022, tip: 0.55, flare: 0.35, gravity: 0.9, delay: 0, duration: 9, sway: 0.25,
  }, [
    part('axis', 'Рукава', 'vn-arm', {
      ...WOOD, attach: 'nodes', from: 0.2, to: 0.95, perNode: 1, turn: 180, angle: { v: 86, var: 0.06, curve: [[0, 0.8], [1, 1.04]] },
      length: { v: 1.7, var: 0.15, curve: [[0, 1], [1, 0.7]] }, internodes: 10, thickness: 0.013, tip: 0.45, gravity: 0.06,
      delay: { v: 0.3, var: 0.02 }, duration: 7, sway: 0.35,
    }, [shoots('vn-sh', 'Побеги', { from: 0.06, to: 1 })]),
    shoots('vn-top', 'Верхние побеги', { attach: 'tip', count: 3, angle: { v: 30, var: 0.15 }, length: { v: 0.9, var: 0.2 }, internodes: 8 }),
  ]),
};
