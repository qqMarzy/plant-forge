// ============================================================================
//  Plant Forge · кирпичики интерфейса: DOM, иконки, ползунки, кривые, окна
// ============================================================================

export function h(tag, attrs, ...kids) {
  const el = document.createElement(tag);
  if (attrs) for (const k in attrs) {
    const v = attrs[k];
    if (v === undefined || v === null || v === false) continue;
    if (k === 'class') el.className = v;
    else if (k === 'style' && typeof v === 'object') { for (const sk in v) { if (sk.startsWith('--')) el.style.setProperty(sk, v[sk]); else el.style[sk] = v[sk]; } }
    else if (k.startsWith('on') && typeof v === 'function') el.addEventListener(k.slice(2), v);
    else if (k === 'html') el.innerHTML = v;
    else el.setAttribute(k, v === true ? '' : v);
  }
  for (const c of kids.flat(Infinity)) {
    if (c === null || c === undefined || c === false) continue;
    el.appendChild(typeof c === 'string' || typeof c === 'number' ? document.createTextNode(String(c)) : c);
  }
  return el;
}

// ---------- иконки (простые штриховые SVG) ----------
const ICONS = {
  axis: '<path d="M12 21V3"/><path d="M12 8.5 8 5.5M12 13.5l4-3M12 18l-3.5-2.5"/>',
  leaf: '<path d="M5 19C5 10.5 10.5 5 19 5c0 8.5-5.5 14-14 14z"/><path d="M5 19 13.5 10.5"/>',
  flower: '<circle cx="12" cy="12" r="2.3"/><path d="M12 9.7c-2.6-3.2-.6-6.2 0-6.2s2.6 3 0 6.2zM14.3 12c3.2-2.6 6.2-.6 6.2 0s-3 2.6-6.2 0zM12 14.3c2.6 3.2.6 6.2 0 6.2s-2.6-3 0-6.2zM9.7 12c-3.2 2.6-6.2.6-6.2 0s3-2.6 6.2 0z"/>',
  fruit: '<circle cx="12" cy="14.5" r="6"/><path d="M12 8.5V4.5M12 8.5c1.4-2 3.4-2.4 5-1.4"/>',
  spines: '<path d="M12 21v-9M12 12 7.5 5.5M12 12l4.5-6.5M12 12V3.5M12 12l-6 .5M12 12l6 .5"/>',
  menu: '<path d="M4 7h16M4 12h16M4 17h16"/>',
  undo: '<path d="M9 7 4.5 11.5 9 16"/><path d="M5 11.5h9.5a5 5 0 0 1 0 10H12"/>',
  redo: '<path d="M15 7l4.5 4.5L15 16"/><path d="M19 11.5H9.5a5 5 0 0 0 0 10H12"/>',
  more: '<circle cx="5.5" cy="12" r="1.3"/><circle cx="12" cy="12" r="1.3"/><circle cx="18.5" cy="12" r="1.3"/>',
  play: '<path d="M8 5.5v13l11-6.5z"/>',
  pause: '<path d="M8 5.5v13M16 5.5v13"/>',
  dice: '<rect x="4" y="4" width="16" height="16" rx="3.5"/><circle cx="9" cy="9" r=".9"/><circle cx="15" cy="15" r=".9"/><circle cx="15" cy="9" r=".9"/><circle cx="9" cy="15" r=".9"/>',
  plus: '<path d="M12 5v14M5 12h14"/>',
  back: '<path d="M14.5 5.5 8 12l6.5 6.5"/>',
  next: '<path d="M9.5 5.5 16 12l-6.5 6.5"/>',
  trash: '<path d="M5 7h14M10 7V5h4v2M7 7l1 12h8l1-12"/>',
  copy: '<rect x="8" y="8" width="12" height="12" rx="2.5"/><path d="M16 8V5.5A1.5 1.5 0 0 0 14.5 4h-9A1.5 1.5 0 0 0 4 5.5v9A1.5 1.5 0 0 0 5.5 16H8"/>',
  download: '<path d="M12 4v11M7.5 10.5 12 15l4.5-4.5M5 19.5h14"/>',
  upload: '<path d="M12 15V4M7.5 8.5 12 4l4.5 4.5M5 19.5h14"/>',
  save: '<path d="M5 4h11l3 3v13H5z"/><path d="M8 4v5h7V4M8 20v-6h8v6"/>',
  new: '<path d="M12 5v14M5 12h14"/>',
  expand: '<path d="M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5"/>',
  shrink: '<path d="M9 4v5H4M15 4v5h5M9 20v-5H4M15 20v-5h5"/>',
  dup: '<rect x="8" y="8" width="11" height="11" rx="2"/><path d="M5 15V6a1 1 0 0 1 1-1h9"/>',
  edit: '<path d="M5 19h4L19 9l-4-4L5 15z"/>',
  fx: '<path d="M14.5 4.5c-2-.6-3.6.3-4 2.5L8.5 19c-.4 2-2 2.6-3.5 2"/><path d="M7 10h7"/><path d="M15 12.5l4.5 5M19.5 12.5l-4.5 5"/>',
  info: '<circle cx="12" cy="12" r="8.5"/><path d="M12 11v5.5M12 7.6v.4"/>',
  close: '<path d="M6 6l12 12M18 6 6 18"/>',
  wind: '<path d="M3 9h11a3 3 0 1 0-3-3M3 15h15a3 3 0 1 1-3 3M3 12h7"/>',
  check: '<path d="M5 12.5l4.5 4.5L19 7.5"/>',
  folder: '<path d="M3.5 7.5a2 2 0 0 1 2-2H10l2 2h6.5a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2z"/>',
};
export function icon(name, cls = '') {
  const s = h('span', { class: 'ic ' + cls });
  s.innerHTML = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round">${ICONS[name] || ''}</svg>`;
  return s;
}

// ---------- форматирование значений ----------
export function fmtNum(v, digits) {
  const a = Math.abs(v);
  const d = digits !== undefined ? digits : a >= 100 ? 0 : a >= 10 ? 1 : a >= 1 ? 2 : a >= 0.1 ? 2 : 3;
  return (+v.toFixed(d)).toString().replace('.', ',');
}
export function fmtValue(def, v) {
  if (def.type === 'int') return String(Math.round(v));
  if (def.type === 'angle') return fmtNum(v, Math.abs(v) < 10 && v % 1 ? 1 : 0) + '°';
  if (def.unit === 'м') {
    const a = Math.abs(v);
    if (a < 0.01) return fmtNum(v * 1000, 1) + ' мм';
    if (a < 1) return fmtNum(v * 100, a < 0.1 ? 1 : 0) + ' см';
    return fmtNum(v, 2) + ' м';
  }
  if (def.unit === 'дн') return fmtNum(v, v < 10 ? 1 : 0) + ' дн';
  if (def.min >= 0 && def.max <= 1 && !def.unit) return Math.round(v * 100) + '%';
  return fmtNum(v);
}

// ---------- шкала ползунка: для широких диапазонов — логарифмическая ----------
export function sliderScale(def) {
  const log = def.min > 0 && def.max / def.min >= 40 && def.type !== 'int' && def.type !== 'angle';
  return log
    ? { toT: v => Math.log(v / def.min) / Math.log(def.max / def.min), toV: t => def.min * Math.pow(def.max / def.min, t) }
    : { toT: v => (v - def.min) / (def.max - def.min), toV: t => def.min + t * (def.max - def.min) };
}
export function snap(def, v) {
  if (def.type === 'int') return Math.round(v);
  const st = def.step || 0.01;
  // шаг пропорционален величине для мелких значений
  const s = Math.min(st, Math.pow(10, Math.floor(Math.log10(Math.max(1e-6, Math.abs(v)))) - 2));
  return Math.round(v / s) * s;
}

// ---------- ползунок ----------
// onInput(t) во время движения, onCommit() по отпусканию
export function slider(t, onInput, onCommit, onStart) {
  const inp = h('input', { type: 'range', min: 0, max: 1000, step: 1, value: Math.round(t * 1000), class: 'rng' });
  const paint = () => inp.style.setProperty('--p', (inp.value / 10) + '%');
  paint();
  let started = false;
  const start = () => { if (!started) { started = true; onStart && onStart(); } };
  inp.addEventListener('pointerdown', start);
  inp.addEventListener('touchstart', start, { passive: true });
  inp.addEventListener('input', () => { start(); paint(); onInput(inp.value / 1000); });
  inp.addEventListener('change', () => { started = false; onCommit && onCommit(); });
  inp.setT = tt => { inp.value = Math.round(tt * 1000); paint(); };
  return inp;
}

// ---------- редактор кривой: точки двигаются пальцем ----------
// pts — [[x,y]...], y в 0..ymax; середина (y=1) — «как есть»
export function curveEditor(pts, onChange, onCommit, opts = {}) {
  const ymax = opts.ymax || 2, W = 300, H = 110, pad = 12;
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('viewBox', `0 0 ${W} ${H}`);
  svg.setAttribute('class', 'curve');
  const X = x => pad + x * (W - pad * 2), Y = y => H - pad - (y / ymax) * (H - pad * 2);
  let drag = -1;
  const evalAt = x => {
    // то же сглаживание, что в ядре (Катмулл–Ром по y)
    if (x <= pts[0][0]) return pts[0][1];
    for (let i = 0; i < pts.length - 1; i++) {
      const a = pts[i], b = pts[i + 1];
      if (x <= b[0]) {
        const t = (x - a[0]) / Math.max(1e-6, b[0] - a[0]);
        const p0 = pts[Math.max(0, i - 1)][1], p3 = pts[Math.min(pts.length - 1, i + 2)][1];
        const t2 = t * t, t3 = t2 * t;
        return 0.5 * ((2 * a[1]) + (-p0 + b[1]) * t + (2 * p0 - 5 * a[1] + 4 * b[1] - p3) * t2 + (-p0 + 3 * a[1] - 3 * b[1] + p3) * t3);
      }
    }
    return pts[pts.length - 1][1];
  };
  const draw = () => {
    let d = '';
    for (let i = 0; i <= 60; i++) { const x = i / 60; d += (i ? 'L' : 'M') + X(x).toFixed(1) + ' ' + Y(Math.max(0, evalAt(x))).toFixed(1); }
    svg.innerHTML = `
      <rect x="${pad}" y="${pad}" width="${W - pad * 2}" height="${H - pad * 2}" rx="8" class="bg"/>
      <line x1="${pad}" x2="${W - pad}" y1="${Y(1)}" y2="${Y(1)}" class="mid"/>
      <path d="${d} L${X(1)} ${Y(0)} L${X(0)} ${Y(0)} Z" class="area"/>
      <path d="${d}" class="ln"/>
      ${pts.map((p, i) => `<circle cx="${X(p[0])}" cy="${Y(p[1])}" r="9" class="pt${i === drag ? ' on' : ''}" data-i="${i}"/>`).join('')}`;
  };
  draw();
  const toLocal = e => {
    const r = svg.getBoundingClientRect();
    return [((e.clientX - r.left) / r.width * W - pad) / (W - pad * 2), ((H - pad) - (e.clientY - r.top) / r.height * H) / (H - pad * 2) * ymax];
  };
  svg.addEventListener('pointerdown', e => {
    const [x] = toLocal(e);
    let best = 0, bd = 1e9;
    pts.forEach((p, i) => { const dd = Math.abs(p[0] - x); if (dd < bd) { bd = dd; best = i; } });
    drag = best;
    svg.setPointerCapture(e.pointerId);
    opts.onStart && opts.onStart();
    move(e);
  });
  const move = e => {
    if (drag < 0) return;
    const [x, y] = toLocal(e);
    pts[drag][1] = Math.round(Math.max(0, Math.min(ymax, y)) * 100) / 100;
    if (drag > 0 && drag < pts.length - 1) pts[drag][0] = Math.round(Math.max(pts[drag - 1][0] + 0.05, Math.min(pts[drag + 1][0] - 0.05, x)) * 100) / 100;
    draw(); onChange(pts);
  };
  svg.addEventListener('pointermove', move);
  const end = () => { if (drag >= 0) { drag = -1; draw(); onCommit && onCommit(pts); } };
  svg.addEventListener('pointerup', end); svg.addEventListener('pointercancel', end);
  return svg;
}

// ---------- нижнее окно (sheet) ----------
export function sheet(title, body, opts = {}) {
  const back = h('div', { class: 'sheet-back' });
  const panel = h('div', { class: 'sheet' + (opts.wide ? ' wide' : '') },
    h('div', { class: 'sheet-head' }, h('div', { class: 'sheet-title' }, title),
      h('button', { class: 'ibtn', 'aria-label': 'Закрыть', onclick: () => close() }, icon('close'))),
    h('div', { class: 'sheet-body' }, body));
  const close = () => { back.classList.remove('show'); setTimeout(() => back.remove(), 220); opts.onClose && opts.onClose(); };
  back.appendChild(panel);
  back.addEventListener('pointerdown', e => { if (e.target === back) close(); });
  document.body.appendChild(back);
  requestAnimationFrame(() => back.classList.add('show'));
  return close;
}

// ---------- всплывающее сообщение ----------
let toastEl = null, toastT = 0;
export function toast(msg, ms = 1800) {
  if (!toastEl) { toastEl = h('div', { class: 'toast' }); document.body.appendChild(toastEl); }
  toastEl.textContent = msg;
  toastEl.classList.add('show');
  clearTimeout(toastT);
  toastT = setTimeout(() => toastEl.classList.remove('show'), ms);
}
