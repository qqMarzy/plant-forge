import { FORMAT } from '../core/schema.js';
import { part } from './util.js';

const head = {
  petals: 22, layers: 1, width: 0.12, widest: 0.58, round: 0.5, open: { v: 90, var: 0.03 }, cup: 0.32, curl: 20, ruffle: 0.1, notch: 0.35,
  center: 0.044, centerHeight: 0.42, sepals: 12, sepalSize: 0.32, bud: 1.0, bloom: 1.2,
  petalBase: '#efe9df', petal: '#f6f2ea', petalTip: '#fbf8f2', centerColor: '#e2b03a', sepalColor: '#7f9460', irregular: 0.45,
};

export default {
  format: FORMAT, id: 'daisy', name: 'Ромашка',
  about: 'Тонкий стебель, лопатчатые листья, корзинки из 21 белого лепестка',
  root: part('axis', 'Стебель', 'da-stem', {
    length: { v: 0.95, var: 0.25 }, internodes: 10, spacing: 0.5, thickness: 0.022, tip: 0.55, flare: 0.2, swell: 0.1,
    curvature: { v: 14, var: 0.05 }, wobble: 4, nod: 18, delay: 0, duration: 3.6,
    colorBase: '#7c8a5a', color: '#8aa066', colorYoung: '#aabd78', sway: 0.75,
  }, [
    part('leaf', 'Листья', 'da-leaf', {
      attach: 'nodes', from: 0.02, to: 0.78, perNode: 1, turn: 137.5, angle: { v: 50, var: 0.05 }, jitter: 16,
      length: { v: 0.34, var: 0.2, curve: [[0, 1], [1, 0.5]] }, width: 0.27, widest: 0.7, pointy: 0.2,
      petiole: 0.3, petioleWidth: 0.006, thickness: 0.035, fold: 0.25, droop: { v: 28, var: 0.05 }, curl: 0.05, wave: 0.35,
      delay: 0.1, duration: 1.2, irregular: 0.6, color: '#6f8556', colorLight: '#a7b884',
    }),
    part('axis', 'Боковые цветоносы', 'da-branch', {
      attach: 'nodes', from: 0.5, to: 0.85, perNode: 1, turn: 137.5, skip: 0.35, angle: { v: 32, var: 0.06 },
      length: { v: 0.42, var: 0.4 }, internodes: 3, spacing: 0, thickness: 0.016, tip: 0.6, curvature: { v: 18, var: 0.05 },
      gravity: 0.35, nod: 14, delay: { v: 0.6, var: 0.02 }, duration: 1.8, colorBase: '#8aa066', color: '#8aa066',
    }, [
      part('flower', 'Корзинка побега', 'da-bflower', Object.assign({ attach: 'tip', count: 1, angle: 0, size: { v: 0.12, var: 0.12 }, delay: 0.2 }, head)),
    ]),
    part('flower', 'Корзинка', 'da-flower', Object.assign({ attach: 'tip', count: 1, angle: 0, size: { v: 0.15, var: 0.1 }, delay: 0.2 }, head)),
  ]),
};
