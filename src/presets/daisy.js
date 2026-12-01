import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

// Ромашка кустиком: розетка зубчатых листьев у земли и несколько цветоносов
// разной высоты, у части — боковые корзинки.
const head = {
  petals: 22, layers: 1, width: 0.12, widest: 0.58, round: 0.5, open: { v: 90, var: 0.03 }, cup: 0.32, curl: 20, ruffle: 0.1, notch: 0.35,
  center: 0.044, centerHeight: 0.42, sepals: 12, sepalSize: 0.32, bud: 1.0, bloom: 1.2,
  petalBase: '#efe9df', petal: '#f6f2ea', petalTip: '#fbf8f2', centerColor: '#e2b03a', sepalColor: '#7f9460', irregular: 0.45,
};
const LEAF = {
  width: 0.3, widest: 0.74, pointy: 0.15, thickness: 0.035, fold: 0.22, curl: 0.05, wave: 0.3,
  teeth: 8, teethDepth: 0.24, lobes: 2, lobeDepth: 0.12, veins: 0.4, shade: 0.35, irregular: 0.6,
  color: '#6a8352', colorLight: '#a3b583', colorYoung: '#93ab6b', sway: 0.6,
};

export default {
  format: FORMAT, id: 'daisy', name: 'Ромашка',
  about: 'Кустик: розетка зубчатых листьев и несколько цветоносов с корзинками из 22 белых лепестков',
  root: part('axis', 'Корневая шейка', 'da-root', {
    length: 0.03, internodes: 1, thickness: 0.018, tip: 0.8, cap: 0.6, delay: 0, duration: 0.5, curvature: 0, nod: 0,
    colorBase: '#7c8a5a', color: '#7c8a5a', colorYoung: '#9aae6c', sway: 0,
  }, [
    part('leaf', 'Розетка', 'da-rosette', {
      ...LEAF, attach: 'base', count: 18, turn: 137.5, stagger: 0.25, jitter: 18, angle: { v: 62, var: 0.06, curve: [[0, 1.3], [1, 0.75]] },
      length: { v: 0.34, var: 0.2, curve: [[0, 0.75], [0.5, 1], [1, 0.8]] }, petiole: 0.4, petioleWidth: 0.0045,
      droop: { v: 30, var: 0.1 }, delay: 0.1, duration: 1.6,
    }),
    part('axis', 'Цветоносы', 'da-stem', {
      attach: 'base', count: 6, turn: 137.5, stagger: 0.6, jitter: 30, angle: { v: 14, var: 0.05 },
      length: { v: 0.85, var: 0.22, curve: [[0, 1.1], [1, 0.75]] }, internodes: 7, spacing: 0.5, thickness: 0.013, tip: 0.6,
      flare: 0.15, swell: 0.12, curvature: { v: 16, var: 0.06 }, wobble: 5, nod: 18, delay: { v: 1.2, var: 0.02 }, duration: 3.2,
      colorBase: '#7c8a5a', color: '#8aa066', colorYoung: '#aabd78', sway: 0.8,
    }, [
      part('leaf', 'Листья стебля', 'da-leaf', {
        ...LEAF, attach: 'nodes', from: 0.05, to: 0.6, perNode: 1, turn: 137.5, angle: { v: 42, var: 0.05 }, jitter: 16,
        length: { v: 0.13, var: 0.2, curve: [[0, 1], [1, 0.55]] }, width: 0.18, petiole: 0, droop: { v: 22, var: 0.08 },
        delay: 0.1, duration: 1.0,
      }),
      part('axis', 'Боковые цветоносы', 'da-branch', {
        attach: 'nodes', from: 0.55, to: 0.85, perNode: 1, turn: 137.5, skip: 0.6, angle: { v: 30, var: 0.06 },
        length: { v: 0.3, var: 0.3 }, internodes: 3, spacing: 0, thickness: 0.0095, tip: 0.6, curvature: { v: 18, var: 0.05 },
        gravity: 0.35, nod: 14, delay: { v: 0.6, var: 0.02 }, duration: 1.6, colorBase: '#8aa066', color: '#8aa066', sway: 0.8,
      }, [
        part('flower', 'Корзинка побега', 'da-bflower', Object.assign({ attach: 'tip', count: 1, angle: 0, size: { v: 0.1, var: 0.12 }, delay: 0.2 }, head)),
      ]),
      part('flower', 'Корзинка', 'da-flower', Object.assign({ attach: 'tip', count: 1, angle: 0, size: { v: 0.13, var: 0.1 }, delay: 0.2 }, head)),
    ]),
  ]),
};
