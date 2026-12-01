import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Плющ. От корня вдоль низа стены-опоры расходятся два уса, из них и из
// корня поднимаются плети. Листья сидят поочерёдно по обе стороны плети и
// смотрят наружу и вниз, так что каждая плеть читается отдельной полосой,
// а между плетями видна стена. У лазающих растений стена включается сама;
// без опоры плети стелются по полу.
const leaves = (id, k = 1) => part('leaf', 'Листья', id, {
  attach: 'nodes', from: 0.02, to: 1, perNode: 1, turn: 180, jitter: 12, angle: { v: 100, var: 0.12 },
  length: { v: 0.17 * k, var: 0.18, curve: [[0, 0.8], [0.2, 1], [0.8, 0.92], [1, 0.45]] },
  width: 0.86, widest: 0.32, pointy: 0.6, petiole: 0.3, petioleWidth: 0.0026, thickness: 0.05,
  fold: 0.12, droop: { v: 22, var: 0.25 }, curl: 0.03, wave: 0.08, twist: 8,
  heart: 0.55, lobes: 2, lobeDepth: 0.34, teeth: 0, veins: 0.6, shade: 0.3,
  delay: 0.05, duration: 1.6, irregular: 0.6, color: '#4b6a36', colorLight: '#86a262', colorYoung: '#8fae58', sway: 0.8,
});
const STEM = {
  spacing: 0, tip: 0.55, swell: 0.2, cap: 0.3, climb: 1, bark: 0.1,
  colorBase: '#6b5d45', color: '#75704d', colorYoung: '#8fa45a',
};
// плеть: тянется вверх по стене, иногда даёт короткий боковой побег
const strand = (id, place) => part('axis', 'Плети', id, {
  ...STEM, internodes: 30, thickness: 0.005, gravity: 0.45, curvature: { v: 5, var: 0.5 }, wobble: 4, nod: 18,
  delay: { v: 0.3, var: 0.3 }, duration: 9, sway: 0.35, ...place,
}, [
  leaves(id + '-lf'),
  part('axis', 'Боковые побеги', id + '-sd', {
    ...STEM, attach: 'nodes', from: 0.15, to: 0.8, perNode: 1, skip: 0.88, turn: 180, angle: { v: 38, var: 0.15 },
    length: { v: 0.4, var: 0.3 }, internodes: 6, thickness: 0.0034, gravity: 0.3,
    curvature: { v: 10, var: 0.3 }, wobble: 6, nod: 16, delay: 0.5, duration: 3, sway: 0.5,
  }, [leaves(id + '-slf', 0.85)]),
]);

export default {
  format: FORMAT, id: 'vine', name: 'Плющ',
  about: 'Лазающая лоза: усы вдоль низа стены, из них поднимаются плети, листья лежат по обе стороны плети, между плетями видна стена. Без опоры стелется по полу',
  root: part('axis', 'Корневая шейка', 'iv-root', {
    length: 0.03, internodes: 1, thickness: 0.012, tip: 0.8, cap: 0.6, delay: 0, duration: 0.5, curvature: 0, nod: 0,
    colorBase: '#6b5d45', color: '#6b5d45', colorYoung: '#8fa45a', sway: 0,
  }, [
    part('axis', 'Усы у земли', 'iv-run', {
      ...STEM, attach: 'base', count: 2, turn: 180, randomTurn: false, phase: 90, jitter: 8, angle: { v: 82, var: 0.04 },
      length: { v: 1.2, var: 0.1 }, internodes: 5, thickness: 0.006, gravity: 0.04, curvature: 4, wobble: 3, nod: 10,
      delay: 0.2, duration: 4, sway: 0.1,
    }, [
      leaves('iv-rlf', 0.85),
      strand('iv-rs', {
        attach: 'nodes', from: 0.3, to: 1, perNode: 1, skip: 0, turn: 180, randomTurn: false, phase: 90, jitter: 6,
        angle: { v: 76, var: 0.08 }, length: { v: 2.1, var: 0.25, curve: [[0, 1.12], [1, 0.7]] },
      }),
    ]),
    strand('iv-cs', {
      attach: 'base', count: 2, turn: 180, randomTurn: false, phase: 90, jitter: 10, angle: { v: 14, var: 0.4 },
      length: { v: 2.5, var: 0.1 }, internodes: 34,
    }),
  ]),
};
