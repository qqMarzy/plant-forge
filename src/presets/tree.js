import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Деревце. Толщина всех осей — по правилу да Винчи (pipe): ствол сам толстеет
// по мере роста кроны, ниже каждой развилки он ровно настолько толще, сколько
// веток держит. Листьев много и они мелкие: вблизи каждый — пара треугольников
// с контуром от шейдера, вдали они сливаются в облака листвы.
// одна «карточка» — веточка с семью листочками по 5–6 см
const LEAF = {
  cluster: 7, length: { v: 0.17, var: 0.15 }, width: 0.55, widest: 0.42, pointy: 0.62, petiole: 0.04, petioleWidth: 0.0012,
  thickness: 0.03, fold: 0.22, droop: { v: 32, var: 0.1 }, curl: 0.05, wave: 0.12, twist: 12,
  teeth: 12, teethDepth: 0.22, veins: 0.5, delay: 0.1, duration: 1.4, irregular: 0.75,
  color: '#5b7a3c', colorLight: '#90ad62', colorYoung: '#9db562', sway: 0.9,
};
const BARK = { colorBase: '#5c4d40', color: '#6c5c4c', colorYoung: '#8b8a58' };

const leaves = (id, place) => part('leaf', 'Листья', id, { ...place, ...LEAF });

const twigs = (id, place) => part('axis', 'Веточки', id, {
  ...place, internodes: 3, spacing: 0, thickness: 0.004, tip: 0.5, pipe: 1, swell: 0, cap: 0.3,
  curvature: { v: 18, var: 0.1 }, gravity: 0.25, wobble: 10, nod: 12, bark: 0.1, delay: 0.2, duration: 1.8,
  colorBase: '#76694f', color: '#7e7652', colorYoung: '#9fae64', sway: 0.8,
}, [
  leaves(id + '-lf', { attach: 'along', from: 0.1, to: 1, count: 6, turn: 137.5, angle: { v: 50, var: 0.06 } }),
]);

const branch = (id, place) => part('axis', 'Ветки', id, {
  ...place, internodes: 4, spacing: 0, thickness: 0.009, tip: 0.4, pipe: 1, swell: 0.04, cap: 0.3,
  curvature: { v: 25, var: 0.1 }, gravity: 0.15, wobble: 9, nod: 10, bark: 0.35, delay: 0.3, duration: 3.5,
  ...BARK, sway: 0.45,
}, [
  twigs(id + '-tw', { attach: 'along', from: 0.15, to: 1, count: 5, turn: 137.5, angle: { v: 45, var: 0.06 }, length: { v: 0.2, var: 0.2 } }),
  leaves(id + '-bl', { attach: 'along', from: 0.3, to: 1, count: 5, turn: 137.5, angle: { v: 50, var: 0.06 } }),
]);

export default {
  format: FORMAT, id: 'tree', name: 'Деревце',
  about: 'Ствол с корневым расширением и корой, развилка на три ветви; ствол толще ровно на свои ветки. Листва — веточки-карточки: пять тысяч листочков ценой семисот',
  root: part('axis', 'Ствол', 'tr-trunk', {
    length: { v: 1.15, var: 0.06 }, internodes: 6, spacing: 0, thickness: 0.03, tip: 0.6, pipe: 1, flare: 0.7, swell: 0.03, cap: 0.2,
    curvature: { v: 12, var: 0.05 }, gravity: 0.1, wobble: 5, nod: 4, bark: 0.75, delay: 0, duration: 8,
    ...BARK, sway: 0.08,
  }, [
    part('axis', 'Главные ветви', 'tr-limb', {
      attach: 'tip', count: 3, turn: 137.5, jitter: 25, angle: { v: 30, var: 0.04 },
      length: { v: 1.0, var: 0.15 }, internodes: 5, spacing: 0, thickness: 0.02, tip: 0.35, pipe: 1, swell: 0.03, cap: 0.3,
      curvature: { v: 22, var: 0.08 }, gravity: 0.3, wobble: 7, nod: 8, bark: 0.6, delay: 0.2, duration: 6,
      ...BARK, sway: 0.25,
    }, [
      branch('tr-br', { attach: 'along', from: 0.2, to: 0.95, count: 6, turn: 137.5,
        angle: { v: 50, var: 0.05, curve: [[0, 1.1], [1, 0.75]] }, length: { v: 0.55, var: 0.15, curve: [[0, 1], [1, 0.55]] } }),
    ]),
    branch('tr-low', { attach: 'along', from: 0.55, to: 0.9, count: 2, turn: 160,
      angle: { v: 62, var: 0.05 }, length: { v: 0.6, var: 0.15 } }),
  ]),
};
