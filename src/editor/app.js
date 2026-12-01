// ============================================================================
//  Plant Forge · редактор видов растений
//
//  Сверху — живое растение (ползунок роста, новое зерно), снизу — дерево
//  частей вида и настройки выбранной части. Всё сохраняется само.
// ============================================================================
import {
  TYPES, GROUPS, paramDefs, rawParam, baseParam, newPart, newSpecies, walkParts, findPart, newId,
  compileSpecies, buildMesh, MeshBuilder, LODS, measurePlant, plantSize,
} from '../core/index.js';
import { PRESETS } from '../presets/index.js';
import { Viewer } from '../viewer/viewer.js';
import { h, icon, fmtValue, fmtNum, sliderScale, snap, slider, curveEditor, sheet, toast } from './ui.js';
import * as store from './store.js';

const clone = o => JSON.parse(JSON.stringify(o));
const PLAY_SECONDS = 24;          // за сколько секунд проигрывается весь рост
const ATTACH_LABELS = { nodes: 'в узлах', along: 'вдоль', tip: 'на верхушке', base: 'у основания', center: 'из центра цветка' };

const S = {
  species: null, seed: 1, inst: null, libId: null,
  sel: null, view: 'tree',
  ageT: 1, playing: false,
  lodMode: 'auto', wind: true, lod: 0,
  open: { 'place': true, 'form': true }, fx: {},
  undo: [], redo: [], editSnap: null,
  dirty: true, meshDirty: true, interactive: false, boundsAt: 0,
  buildMs: 0, lastBuild: 0, tris: 0, plantH: 1, size: 0.5, lodTris: null, lodTrisAt: 0,
  detail: (() => { try { return +localStorage.getItem('plantforge.detail') || 1; } catch (e) { return 1; } })(),
  wall: (() => { try { return localStorage.getItem('plantforge.wall') === '1'; } catch (e) { return false; } })(),
};
const WALL_Z = -0.18;
const env = () => S.wall ? { wall: { z: WALL_Z } } : null;
const LOD_MODES = ['auto', 0, 1, 2, 3];

let viewer, B, Bb, els = {};

// ============================================================================
//  запуск
// ============================================================================
export function start(root) {
  const canvas = h('canvas', { id: 'gl' });
  els.day = h('div', { class: 'day' });
  els.lod = h('button', { class: 'chip', onclick: cycleLod });
  els.seed = h('div', { class: 'seedno' });
  els.play = h('button', { class: 'rbtn', 'aria-label': 'Рост', onclick: togglePlay }, icon('play'));
  els.age = slider(1, t => { S.ageT = t; S.playing = false; updPlay(); S.meshDirty = true; updDay(); }, null, null);
  els.age.classList.add('age');
  els.dice = h('button', { class: 'rbtn', 'aria-label': 'Новое растение этого вида', onclick: newSeed }, icon('dice'));
  els.expand = h('button', { class: 'ibtn glass', 'aria-label': 'Развернуть', onclick: toggleExpand }, icon('expand'));
  const stage = h('section', { id: 'stage' }, canvas,
    h('div', { class: 'ov top' }, h('div', null, els.day, els.seed), h('div', { class: 'ovr' }, els.lod, els.expand)),
    h('div', { class: 'ov bottom' }, els.play, els.age, els.dice));
  els.name = h('button', { class: 'spname', onclick: renameSpecies });
  els.undo = h('button', { class: 'ibtn', 'aria-label': 'Отменить', onclick: undo }, icon('undo'));
  els.redo = h('button', { class: 'ibtn', 'aria-label': 'Вернуть', onclick: redo }, icon('redo'));
  const top = h('header', { id: 'top' },
    h('button', { class: 'ibtn', 'aria-label': 'Библиотека', onclick: openLibrary }, icon('menu')),
    els.name, h('div', { class: 'grow' }), els.undo, els.redo,
    h('button', { class: 'ibtn', 'aria-label': 'Настройки', onclick: openSettings }, icon('more')));
  els.panel = h('div', { class: 'panel-in' });
  const panel = h('section', { id: 'panel' }, els.panel);
  root.append(top, stage, panel);

  try { viewer = new Viewer(canvas); }
  catch (e) { stage.append(h('div', { class: 'fatal' }, e.message)); return; }
  B = new MeshBuilder(); Bb = new MeshBuilder();

  // восстановить последнюю работу или открыть первый пример
  const cur = store.loadCurrent();
  let ok = false;
  if (cur && cur.species) {
    try { S.species = store.validate(cur.species); S.seed = cur.seed || 1; S.libId = cur.libId || null; ok = true; } catch (e) { ok = false; }
  }
  if (!ok) S.species = clone(PRESETS[0]);
  recompile(); viewer.fit(); renderAll();

  addEventListener('keydown', e => {
    if (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA') return;
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') { e.preventDefault(); e.shiftKey ? redo() : undo(); }
    else if (e.key === ' ') { e.preventDefault(); togglePlay(); }
  });
  let last = performance.now();
  const loop = now => {
    requestAnimationFrame(loop);
    const dt = Math.min(0.1, (now - last) / 1000); last = now;
    tick(dt, now);
  };
  requestAnimationFrame(loop);
}

// ============================================================================
//  растение: компиляция и сборка
// ============================================================================
function recompile() {
  try {
    S.inst = compileSpecies(S.species, S.seed);
    if (S.inst.overflow) toast('Слишком много органов — показаны первые ' + S.inst.organs);
  } catch (e) { console.error(e); toast('Ошибка: ' + e.message); }
  S.dirty = false; S.meshDirty = true;
  const now = performance.now();
  if (!S.interactive || now - S.boundsAt > 400) updateBounds();
}
function updateBounds() {
  if (!S.inst) return;
  const b = measurePlant(S.inst, S.inst.days, env());
  if (isFinite(b.min[0])) { viewer.setBounds(b.min, b.max); S.plantH = Math.max(0.2, b.max[1]); }
  viewer.wall = S.wall ? { z: WALL_Z, w: Math.max(2.5, Math.max(Math.abs(b.min[0]), Math.abs(b.max[0])) * 1.35), h: Math.max(2.5, S.plantH * 1.25) } : null;
  S.boundsAt = performance.now();
  S.lodTrisAt = performance.now() + 700;      // число треугольников по уровням — чуть позже, когда правки стихнут
}
// как в игре (LODGroup): уровень — по доле высоты экрана, которую занимает растение сейчас
function autoLod() {
  if (S.lodMode !== 'auto') return S.lodMode;
  const f = viewer.screenFraction(S.size);
  let l = LODS.length - 1;
  for (let i = 0; i < LODS.length; i++) if (f >= LODS[i].screen) { l = i; break; }
  if (S.interactive && l === 0 && S.tris > 25000) l = 1;     // пока тянешь ползунок — полегче
  return l;
}
// сколько треугольников у взрослого растения на каждом уровне
function countLodTris() {
  if (!S.inst) return;
  const size = plantSize(measurePlant(S.inst, S.inst.days, env()));
  S.lodTris = LODS.map((_, l) => buildMesh(S.inst, S.inst.days, { lod: l, size, detail: S.detail, builder: Bb, env: env() }).tris);
  if (els.lodTris && els.lodTris.isConnected) els.lodTris.replaceChildren(...lodTrisView());
}
function lodTrisView() {
  if (!S.lodTris) return [h('span', { class: 'dim' }, 'считаю…')];
  return S.lodTris.map((n, l) => h('span', { class: 'lt' + (l === S.lod ? ' on' : '') }, h('i', null, 'LOD' + l), ' ' + fmtTris(n)));
}
const fmtTris = n => n >= 1000 ? fmtNum(n / 1000, n >= 10000 ? 0 : 1) + 'k' : String(n);
function tick(dt, now) {
  if (S.playing && S.inst) {
    S.ageT = Math.min(1, S.ageT + dt / PLAY_SECONDS);
    els.age.setT(S.ageT); updDay();
    S.meshDirty = true;
    if (S.ageT >= 1) { S.playing = false; updPlay(); }
  }
  if (S.interactive && now - S.lastEditAt > 350) { S.interactive = false; S.meshDirty = true; updateBounds(); }
  if (S.dirty) recompile();
  if (!S.interactive && S.lodTrisAt && now > S.lodTrisAt) { S.lodTrisAt = 0; countLodTris(); }
  const lod = autoLod();
  if (lod !== S.lod) { S.lod = lod; S.meshDirty = true; }
  // пересборка с учётом скорости устройства (во время роста — не чаще, чем успеваем)
  if (S.meshDirty && S.inst && now - S.lastBuild >= (S.playing ? S.buildMs * 1.2 : 0)) {
    const t0 = performance.now();
    try {
      const age = S.inst.days * S.ageT;
      S.size = plantSize(measurePlant(S.inst, age, env()));
      const l2 = autoLod();
      if (l2 !== S.lod) S.lod = l2;
      buildMesh(S.inst, age, { lod: S.lod, size: S.size, detail: S.detail, builder: B, env: env() }); viewer.setMesh(B);
    } catch (e) { console.error(e); toast('Ошибка сборки: ' + e.message); }
    S.buildMs = S.buildMs * 0.7 + (performance.now() - t0) * 0.3;
    S.lastBuild = now; S.meshDirty = false; S.tris = B.tris;
    viewer.contact = Math.min(1, S.ageT * 6);
    updLod();
    if (els.trisInfo && els.trisInfo.isConnected) els.trisInfo.textContent = fmtTris(S.tris);
    if (els.lodTris && els.lodTris.isConnected) els.lodTris.replaceChildren(...lodTrisView());
  }
  viewer.wind = S.wind ? 1 : 0;
  viewer.render(now / 1000);
}

// ============================================================================
//  история изменений
// ============================================================================
const snap0 = () => JSON.stringify(S.species);
function beginEdit() { if (!S.editSnap) S.editSnap = snap0(); }
function endEdit() {
  if (S.editSnap && S.editSnap !== snap0()) { S.undo.push(S.editSnap); if (S.undo.length > 80) S.undo.shift(); S.redo = []; }
  S.editSnap = null; persist(); updUndo();
}
function commit(fn, rerender = true) {
  const before = snap0();
  fn();
  if (before !== snap0()) { S.undo.push(before); if (S.undo.length > 80) S.undo.shift(); S.redo = []; }
  S.dirty = true; persist(); updUndo();
  if (rerender) renderPanel();
}
function live() { S.dirty = true; S.interactive = true; S.lastEditAt = performance.now(); }
function undo() {
  if (!S.undo.length) return;
  S.redo.push(snap0()); S.species = JSON.parse(S.undo.pop());
  afterHistory();
}
function redo() {
  if (!S.redo.length) return;
  S.undo.push(snap0()); S.species = JSON.parse(S.redo.pop());
  afterHistory();
}
function afterHistory() {
  if (S.sel && !findPart(S.species.root, S.sel)) { S.sel = null; S.view = 'tree'; }
  S.dirty = true; persist(); renderAll();
}
let persistT = 0;
function persist() {
  clearTimeout(persistT);
  persistT = setTimeout(() => store.saveCurrent({ species: S.species, seed: S.seed, libId: S.libId }), 250);
}
function loadSpecies(sp, libId = null, keepHistory = true) {
  if (keepHistory && S.species) { S.undo.push(snap0()); S.redo = []; }
  S.species = store.validate(clone(sp)); S.libId = libId;
  // лазающему растению сразу ставим стену-опору (выключить можно в настройках просмотра)
  let climbs = false;
  walkParts(S.species.root, p => { if (p.type === 'axis' && baseParam(p, 'climb') > 0) climbs = true; });
  if (climbs && !S.wall) S.wall = true;
  S.sel = null; S.view = 'tree'; S.ageT = 1; S.playing = false;
  S.dirty = true; recompile(); viewer.fit(); persist(); renderAll();
  els.age.setT(1);
}

// ============================================================================
//  верхняя панель и окно просмотра
// ============================================================================
function renderAll() { els.name.textContent = S.species.name; updUndo(); updPlay(); updDay(); renderPanel(); }
function updUndo() { els.undo.disabled = !S.undo.length; els.redo.disabled = !S.redo.length; }
function updPlay() { els.play.replaceChildren(icon(S.playing ? 'pause' : 'play')); }
function updDay() {
  if (!S.inst) return;
  const d = S.inst.days * S.ageT;
  els.day.textContent = `День ${fmtNum(d, d < 10 ? 1 : 0)} из ${fmtNum(S.inst.days, 0)}`;
  els.seed.textContent = `растение № ${S.seed}`;
}
function updLod() {
  els.lod.textContent = `${S.lodMode === 'auto' ? 'авто · ' : ''}LOD ${S.lod} · ${fmtTris(S.tris)} △`;
}
function togglePlay() {
  if (!S.playing && S.ageT >= 0.999) S.ageT = 0;
  S.playing = !S.playing; updPlay();
}
function newSeed() {
  S.seed = 1 + Math.floor(Math.random() * 99999);
  S.dirty = true; updDay(); persist();
}
function cycleLod() {
  S.lodMode = LOD_MODES[(LOD_MODES.indexOf(S.lodMode) + 1) % LOD_MODES.length];
  S.meshDirty = true; updLod();
  toast(S.lodMode === 'auto' ? 'Детализация: по размеру на экране' : `Детализация: ${LODS[S.lodMode].name} (LOD ${S.lodMode})`);
}
function toggleExpand() {
  document.body.classList.toggle('focus');
  els.expand.replaceChildren(icon(document.body.classList.contains('focus') ? 'shrink' : 'expand'));
  setTimeout(() => viewer.resize(), 260);
}

// ============================================================================
//  панель: дерево частей и настройки части
// ============================================================================
function renderPanel() {
  const st = els.panel.parentNode.scrollTop;
  const found = S.sel ? findPart(S.species.root, S.sel) : null;
  els.panel.replaceChildren(S.view === 'part' && found ? partView(found.part, found.parent) : treeView());
  els.panel.parentNode.scrollTop = S.keepScroll ? st : 0;
  S.keepScroll = false;
}
function openPart(id) {
  S.sel = id; S.view = 'part'; renderPanel();
  if (S.inst && S.inst.partIndex[id]) viewer.highlight(S.inst.partIndex[id]);
}
function backToTree() { S.view = 'tree'; renderPanel(); }

function placeSummary(p, parent) {
  if (!parent) return 'основа растения';
  const a = baseParam(p, 'attach');
  const att = parent.type === 'flower' ? 'center' : (a === 'center' ? 'tip' : a);
  let s = ATTACH_LABELS[att] || att;
  if (att === 'nodes') { const n = baseParam(p, 'perNode'); if (n > 1) s += ` по ${n}`; }
  else { const c = baseParam(p, 'count'); s += `, ${c}${att === 'along' && baseParam(p, 'onRibs') ? ' на ребро' : ''}`; }
  return s;
}

function nodeRow(p, parent, depth, opts = {}) {
  const T = TYPES[p.type];
  return h('div', { class: 'node' + (p.id === S.sel ? ' sel' : ''), style: { '--d': depth }, onclick: () => openPart(p.id) },
    depth ? h('span', { class: 'guide' }) : null,
    icon(T.icon, 'ty ty-' + p.type),
    h('span', { class: 'nm' }, h('b', null, p.name), h('small', null, T.label + ' · ' + placeSummary(p, parent))),
    T.children.length && !opts.noAdd ? h('button', { class: 'ibtn add', 'aria-label': 'Добавить внутрь', onclick: e => { e.stopPropagation(); pickType(p); } }, icon('plus')) : null,
    icon('next', 'chev'));
}

function treeView() {
  const list = h('div', { class: 'nodes' });
  walkParts(S.species.root, (p, parent, depth) => list.append(nodeRow(p, parent, depth)));
  const I = S.inst;
  return h('div', { class: 'view' },
    h('div', { class: 'vh' }, h('div', { class: 'vt' }, 'Части растения'),
      h('div', { class: 'vs' }, 'Нажми на часть, чтобы настроить её. «+» вкладывает новую часть внутрь.')),
    list,
    I ? h('div', { class: 'info' },
      h('div', null, h('b', null, fmtNum(I.days, 0) + ' дн'), h('span', null, 'до полного роста')),
      h('div', null, h('b', null, String(I.organs)), h('span', null, 'органов')),
      h('div', null, els.trisInfo = h('b', null, fmtTris(S.tris)), h('span', null, 'треугольников сейчас'))) : null,
    I ? h('div', { class: 'lods' }, h('div', { class: 'vs' }, 'Взрослое растение по уровням детализации:'),
      els.lodTris = h('div', { class: 'ltrow' }, ...lodTrisView())) : null,
    h('div', { class: 'about' }, S.species.about || ''));
}

function crumbs(p) {
  const path = [];
  const find = (node, trail) => {
    if (node.id === p.id) { path.push(...trail, node); return true; }
    return (node.children || []).some(c => find(c, trail.concat(node)));
  };
  find(S.species.root, []);
  return h('div', { class: 'crumbs' }, path.map((n, i) => [
    i ? icon('next', 'sep') : null,
    h('button', { class: 'crumb' + (n.id === p.id ? ' cur' : ''), onclick: () => n.id !== p.id && openPart(n.id) }, n.name)]));
}

function partView(p, parent) {
  const T = TYPES[p.type], isRoot = !parent;
  const base = {};
  for (const d of paramDefs(p.type, isRoot)) base[d.key] = baseParam(p, d.key);
  const defs = paramDefs(p.type, isRoot).filter(d => !d.show || d.show(base));
  const groups = GROUPS.map(g => {
    const list = defs.filter(d => d.group === g.id);
    if (!list.length) return null;
    const key = g.id, open = !!S.open[key];
    return h('div', { class: 'grp' + (open ? ' open' : '') },
      h('button', { class: 'gh', onclick: () => { S.open[key] = !open; S.keepScroll = true; renderPanel(); } },
        h('span', null, g.label), icon('next', 'chev')),
      open ? h('div', { class: 'gb' }, list.map(d => paramRow(p, d, isRoot, parent))) : null);
  });
  const kids = (p.children || []).map(c => nodeRow(c, p, 0));
  return h('div', { class: 'view' },
    h('div', { class: 'ph' },
      h('button', { class: 'ibtn', 'aria-label': 'Ко всем частям', onclick: backToTree }, icon('back')),
      icon(T.icon, 'ty ty-' + p.type),
      h('button', { class: 'pname', onclick: () => renamePart(p) }, p.name, icon('edit', 'pen')),
      h('div', { class: 'grow' }),
      h('button', { class: 'ibtn', 'aria-label': 'Действия', onclick: () => partMenu(p, parent) }, icon('more'))),
    crumbs(p),
    h('div', { class: 'ptype' }, h('b', null, T.label), ' — ', T.about.toLowerCase()),
    groups,
    T.children.length ? h('div', { class: 'kids' },
      h('div', { class: 'kh' }, 'Внутри этой части'),
      kids.length ? kids : h('div', { class: 'empty' }, 'Пока ничего. Добавь лист, цветок или ещё одну ось.'),
      h('div', { class: 'addrow' }, T.children.map(t =>
        h('button', { class: 'addbtn', onclick: () => addPart(p, t) }, icon(TYPES[t].icon, 'ty ty-' + t), '+ ', TYPES[t].label)))) : null);
}

// ---------- строки параметров ----------
function labelEl(d) {
  const lab = h('span', { class: 'lab' }, d.label);
  if (d.hint) {
    lab.append(icon('info', 'hint-i'));
    lab.addEventListener('click', e => { e.stopPropagation(); const row = lab.closest('.prm'); row.classList.toggle('showhint'); });
  }
  return lab;
}
function hintEl(d) { return d.hint ? h('div', { class: 'hint' }, d.hint) : ''; }

function paramRow(p, d, isRoot, parent) {
  if (d.type === 'color') return colorRow(p, d);
  if (d.type === 'enum') return enumRow(p, d, parent);
  if (d.type === 'bool') return boolRow(p, d);
  if (d.type === 'curve') return profileRow(p, d);
  return numberRow(p, d, isRoot);
}

const getRaw = (p, k) => rawParam(p, k);
function setNumber(p, d, patch) {
  const raw = getRaw(p, d.key);
  const cur = raw && typeof raw === 'object' ? Object.assign({}, raw) : { v: raw };
  Object.assign(cur, patch);
  if (!cur.var) delete cur.var;
  if (!cur.curve) delete cur.curve;
  p.params[d.key] = (cur.var || cur.curve) ? cur : cur.v;
}

// единицы для ввода точного значения
function inputUnit(d, v) {
  if (d.unit === 'м') { const a = Math.abs(v); return a < 0.01 ? { k: 1000, u: 'мм' } : a < 1 ? { k: 100, u: 'см' } : { k: 1, u: 'м' }; }
  if (d.type === 'angle') return { k: 1, u: '°' };
  if (d.unit === 'дн') return { k: 1, u: 'дн' };
  if (d.min >= 0 && d.max <= 1 && !d.unit && d.type !== 'int') return { k: 100, u: '%' };
  return { k: 1, u: '' };
}

function numberRow(p, d, isRoot) {
  const raw = getRaw(p, d.key);
  const obj = raw && typeof raw === 'object' ? raw : null;
  let v = obj ? obj.v : raw;
  if (typeof v !== 'number' || !isFinite(v)) v = d.def;
  const sc = sliderScale(d);
  const fxKey = p.id + '.' + d.key;
  const canFx = d.vary || (d.curve && !isRoot);
  const hasFx = obj && (obj.var || obj.curve);
  const valEl = h('button', { class: 'val' }, fmtValue(d, v));
  const row = h('div', { class: 'prm' });
  const rng = slider(Math.max(0, Math.min(1, sc.toT(v))), t => {
    const nv = snap(d, sc.toV(t));
    setNumber(p, d, { v: nv }); valEl.textContent = fmtValue(d, nv); live();
  }, endEdit, beginEdit);
  valEl.addEventListener('click', () => {
    const cur = obj ? (getRaw(p, d.key).v) : getRaw(p, d.key);
    const { k, u } = inputUnit(d, cur);
    const inp = h('input', { type: 'text', inputmode: 'decimal', class: 'valin', value: String(+(cur * k).toFixed(4)).replace('.', ',') });
    const done = () => {
      const x = parseFloat(inp.value.replace(',', '.'));
      if (isFinite(x)) {
        let nv = Math.max(d.min, Math.min(d.max, x / k));
        if (d.type === 'int') nv = Math.round(nv);
        commit(() => setNumber(p, d, { v: nv }), false);
        live();
      }
      S.keepScroll = true; renderPanel();
    };
    inp.addEventListener('keydown', e => { if (e.key === 'Enter') inp.blur(); });
    inp.addEventListener('blur', done);
    valEl.replaceWith(h('span', { class: 'valwrap' }, inp, u ? h('i', null, u) : null));
    inp.focus(); inp.select();
  });
  const fxBtn = canFx ? h('button', { class: 'fx' + (hasFx ? ' on' : '') + (S.fx[fxKey] ? ' open' : ''), 'aria-label': 'Разброс и кривая',
    onclick: () => { S.fx[fxKey] = !S.fx[fxKey]; S.keepScroll = true; renderPanel(); } }, 'ƒ') : null;
  row.append(h('div', { class: 'pl' }, labelEl(d), h('span', { class: 'grow' }), valEl, fxBtn), hintEl(d), rng);
  if (canFx && S.fx[fxKey]) row.append(fxDrawer(p, d, isRoot));
  return row;
}

function fxDrawer(p, d, isRoot) {
  const raw = getRaw(p, d.key);
  const obj = raw && typeof raw === 'object' ? raw : { v: raw };
  const box = h('div', { class: 'fxd' });
  if (d.vary) {
    const lbl = h('span', { class: 'val' }, '± ' + Math.round((obj.var || 0) * 100) + '%');
    const rng = slider((obj.var || 0) / 0.5, t => {
      const nv = Math.round(t * 0.5 * 1000) / 1000;
      setNumber(p, d, { var: nv }); lbl.textContent = '± ' + Math.round(nv * 100) + '%'; live();
    }, endEdit, beginEdit);
    box.append(h('div', { class: 'pl' }, h('span', { class: 'lab' }, 'Разброс у разных органов'), h('span', { class: 'grow' }), lbl), rng);
  }
  if (d.curve && !isRoot) {
    const on = !!obj.curve;
    const attach = baseParam(p, 'attach');
    const ends = attach === 'nodes' || attach === 'along' ? ['низ родителя', 'верх'] : ['первый', 'последний'];
    box.append(h('label', { class: 'tg' },
      h('input', { type: 'checkbox', checked: on, onchange: e => commit(() => setNumber(p, d, { curve: e.target.checked ? [[0, 1], [0.33, 1], [0.67, 1], [1, 1]] : null })) }),
      h('span', { class: 'sw' }), h('span', null, 'Меняется по положению')));
    if (on) {
      const pts = obj.curve.map(q => q.slice());
      box.append(curveEditor(pts, np => { setNumber(p, d, { curve: np.map(q => q.slice()) }); live(); }, () => endEdit(), { onStart: beginEdit }),
        h('div', { class: 'cends' }, h('span', null, ends[0]), h('span', null, '100% — пунктир'), h('span', null, ends[1])));
    }
  }
  return box;
}

function colorRow(p, d) {
  const v = getRaw(p, d.key) || d.def;
  const sw = h('span', { class: 'swatch', style: { background: v } });
  const hex = h('span', { class: 'hex' }, v.toUpperCase());
  const inp = h('input', { type: 'color', value: v, class: 'colin' });
  inp.addEventListener('focus', beginEdit); inp.addEventListener('click', beginEdit);
  inp.addEventListener('input', () => { p.params[d.key] = inp.value; sw.style.background = inp.value; hex.textContent = inp.value.toUpperCase(); live(); });
  inp.addEventListener('change', endEdit);
  return h('label', { class: 'prm colrow' }, h('span', { class: 'lab' }, d.label), h('span', { class: 'grow' }), hex, sw, inp);
}

function enumRow(p, d, parent) {
  let opts = d.options;
  if (d.key === 'attach') opts = parent && parent.type === 'flower' ? opts.filter(o => o[0] === 'center') : opts.filter(o => o[0] !== 'center');
  const cur = baseParam(p, d.key);
  return h('div', { class: 'prm' }, h('div', { class: 'pl' }, labelEl(d)), hintEl(d),
    h('div', { class: 'chips' }, opts.map(([k, lab]) => h('button', { class: 'chipb' + (k === cur ? ' on' : ''),
      onclick: () => commit(() => { p.params[d.key] = k; }) }, lab))));
}

function boolRow(p, d) {
  const cur = !!baseParam(p, d.key);
  return h('div', { class: 'prm' },
    h('label', { class: 'tg' }, h('input', { type: 'checkbox', checked: cur, onchange: e => commit(() => { p.params[d.key] = e.target.checked; }) }),
      h('span', { class: 'sw' }), labelEl(d)), hintEl(d));
}

function profileRow(p, d) {
  const cur = getRaw(p, d.key);
  const row = h('div', { class: 'prm' },
    h('label', { class: 'tg' }, h('input', { type: 'checkbox', checked: !!cur,
      onchange: e => commit(() => { p.params[d.key] = e.target.checked ? [[0, 1], [0.33, 1], [0.67, 1], [1, 1]] : null; }) }),
    h('span', { class: 'sw' }), labelEl(d)), hintEl(d));
  if (cur) {
    const pts = cur.map(q => q.slice());
    row.append(curveEditor(pts, np => { p.params[d.key] = np.map(q => q.slice()); live(); }, () => endEdit(), { onStart: beginEdit }),
      h('div', { class: 'cends' }, h('span', null, 'основание'), h('span', null, '100% — пунктир'), h('span', null, 'верхушка')));
  }
  return row;
}

// ============================================================================
//  действия с частями
// ============================================================================
function uniqueName(parent, base) {
  const names = new Set((parent.children || []).map(c => c.name));
  if (!names.has(base)) return base;
  for (let i = 2; ; i++) if (!names.has(base + ' ' + i)) return base + ' ' + i;
}
function addPart(parent, type) {
  const np = newPart(type, uniqueName(parent, TYPES[type].label));
  if (parent.type === 'flower') np.params.attach = 'center';
  else if (type === 'fruit') Object.assign(np.params, { attach: 'nodes', perNode: 1, angle: 50, stagger: 0, from: 0.3, to: 0.9 });
  commit(() => parent.children.push(np), false);
  openPart(np.id);
  toast(`Добавлено: ${TYPES[type].label.toLowerCase()} — настрой его ниже`);
}
function pickType(parent) {
  const T = TYPES[parent.type];
  const close = sheet('Что добавить в «' + parent.name + '»?', h('div', { class: 'list' },
    T.children.map(t => h('button', { class: 'li', onclick: () => { close(); addPart(parent, t); } },
      icon(TYPES[t].icon, 'ty ty-' + t), h('span', null, h('b', null, TYPES[t].label), h('small', null, TYPES[t].about))))));
}
function cloneWithIds(p) {
  const c = clone(p);
  walkParts(c, q => { q.id = newId(q.type[0]); });
  return c;
}
function partMenu(p, parent) {
  const items = [
    h('button', { class: 'li', onclick: () => { close(); renamePart(p); } }, icon('edit'), h('span', null, h('b', null, 'Переименовать'))),
  ];
  if (parent) {
    items.push(h('button', { class: 'li', onclick: () => {
      close();
      const c = cloneWithIds(p); c.name = uniqueName(parent, p.name);
      commit(() => parent.children.splice(parent.children.indexOf(p) + 1, 0, c), false);
      openPart(c.id); toast('Копия создана');
    } }, icon('dup'), h('span', null, h('b', null, 'Сделать копию'), h('small', null, 'Вместе со всем, что внутри'))));
    const del = h('button', { class: 'li danger', onclick: () => {
      if (!del.classList.contains('confirm')) { del.classList.add('confirm'); del.querySelector('b').textContent = 'Точно удалить? Нажми ещё раз'; return; }
      close();
      commit(() => parent.children.splice(parent.children.indexOf(p), 1), false);
      S.sel = parent.id; S.view = 'part'; renderPanel(); toast('Удалено. Вернуть — кнопкой ↶');
    } }, icon('trash'), h('span', null, h('b', null, 'Удалить'), h('small', null, 'Вместе со всем, что внутри')));
    items.push(del);
  }
  const close = sheet(p.name, h('div', { class: 'list' }, items));
}
function askText(title, value, onOk) {
  const inp = h('input', { type: 'text', class: 'tin', value });
  const ok = () => { const v = inp.value.trim(); if (v) { close(); onOk(v); } };
  inp.addEventListener('keydown', e => { if (e.key === 'Enter') ok(); });
  const close = sheet(title, h('div', { class: 'form' }, inp, h('button', { class: 'btn main', onclick: ok }, 'Готово')));
  setTimeout(() => { inp.focus(); inp.select(); }, 250);
}
function renamePart(p) { askText('Название части', p.name, v => { commit(() => { p.name = v; }); }); }
function renameSpecies() { askText('Название вида', S.species.name, v => { commit(() => { S.species.name = v; }); els.name.textContent = v; }); }

// ============================================================================
//  библиотека и настройки
// ============================================================================
function openLibrary() {
  const lib = store.listLibrary();
  const close = sheet('Виды растений', h('div', { class: 'lib' },
    h('div', { class: 'acts' },
      h('button', { class: 'btn main', onclick: () => {
        const id = store.saveToLibrary(clone(S.species), S.libId);
        if (id) { S.libId = id; persist(); toast('Сохранено в «Мои виды»'); close(); } else toast('Не получилось сохранить: память браузера недоступна');
      } }, icon('save'), S.libId ? 'Сохранить' : 'Сохранить в мои виды'),
      h('button', { class: 'btn', onclick: () => { close(); loadSpecies(newSpecies()); toast('Новый вид: стебель, листья и цветок'); } }, icon('new'), 'Новый вид')),
    h('div', { class: 'sec' }, 'Мои виды'),
    lib.length ? h('div', { class: 'list' }, lib.map(e => h('div', { class: 'li' + (e.id === S.libId ? ' cur' : '') },
      h('button', { class: 'lim', onclick: () => { close(); loadSpecies(e.species, e.id); } }, icon('folder'),
        h('span', null, h('b', null, e.name), h('small', null, new Date(e.saved).toLocaleString('ru-RU', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })))),
      h('button', { class: 'ibtn', 'aria-label': 'Удалить', onclick: ev => {
        const b = ev.currentTarget;
        if (!b.classList.contains('confirm')) { b.classList.add('confirm'); toast('Нажми ещё раз, чтобы удалить «' + e.name + '»'); return; }
        store.deleteFromLibrary(e.id); if (S.libId === e.id) S.libId = null; close(); openLibrary();
      } }, icon('trash')))))
      : h('div', { class: 'empty' }, 'Здесь появятся виды, которые ты сохранишь.'),
    h('div', { class: 'sec' }, 'Примеры — все собраны из одних и тех же частей'),
    h('div', { class: 'list' }, PRESETS.map(pr => h('button', { class: 'li', onclick: () => { close(); loadSpecies(pr); } },
      icon(pr.root.children.some(c => c.type === 'spines') ? 'spines' : pr.root.children.some(c => c.type === 'flower') ? 'flower' : 'leaf', 'ty'),
      h('span', null, h('b', null, pr.name), h('small', null, pr.about))))),
    h('div', { class: 'sec' }, 'Файл для Unity'),
    h('div', { class: 'acts' },
      h('button', { class: 'btn', onclick: () => { store.downloadFile(S.species); toast('Файл сохранён'); } }, icon('download'), 'Скачать .json'),
      h('button', { class: 'btn', onclick: async () => {
        try { await navigator.clipboard.writeText(store.exportText(S.species)); toast('Скопировано'); } catch (e) { toast('Не удалось скопировать'); }
      } }, icon('copy'), 'Копировать'),
      h('button', { class: 'btn', onclick: () => { close(); importDialog(); } }, icon('upload'), 'Открыть файл'))), { wide: true });
}
function importDialog() {
  const ta = h('textarea', { class: 'tin area', placeholder: 'Вставь сюда текст файла .plant.json' });
  const file = h('input', { type: 'file', accept: '.json,application/json', style: { display: 'none' } });
  const load = text => {
    try { const sp = store.parseImport(text); close(); loadSpecies(sp); toast('Вид открыт: ' + sp.name); }
    catch (e) { toast('Не получилось: ' + e.message, 3000); }
  };
  file.addEventListener('change', () => { const f = file.files[0]; if (f) f.text().then(load); });
  const close = sheet('Открыть вид из файла', h('div', { class: 'form' },
    h('button', { class: 'btn', onclick: () => file.click() }, icon('folder'), 'Выбрать файл'), file,
    h('div', { class: 'or' }, 'или вставь текст'), ta,
    h('button', { class: 'btn main', onclick: () => load(ta.value) }, 'Открыть')));
}
function openSettings() {
  const lodBtns = LOD_MODES.map(m => h('button', { class: 'chipb' + (S.lodMode === m ? ' on' : ''),
    onclick: () => { S.lodMode = m; S.meshDirty = true; updLod(); close(); openSettings(); } }, m === 'auto' ? 'Авто' : LODS[m].name));
  const DET = [0.5, 0.75, 1, 1.5, 2];
  const detBtns = DET.map(d => h('button', { class: 'chipb' + (Math.abs(S.detail - d) < 1e-6 ? ' on' : ''),
    onclick: () => {
      S.detail = d; S.meshDirty = true; S.lodTrisAt = performance.now() + 50;
      try { localStorage.setItem('plantforge.detail', String(d)); } catch (e) { /* приватный режим */ }
      close(); openSettings();
    } }, '×' + fmtNum(d, d % 1 ? 2 : 0)));
  const close = sheet('Настройки просмотра', h('div', { class: 'form' },
    h('label', { class: 'tg' }, h('input', { type: 'checkbox', checked: S.wind, onchange: e => { S.wind = e.target.checked; } }), h('span', { class: 'sw' }), h('span', null, 'Лёгкий ветер')),
    h('div', { class: 'sec' }, 'Детализация (LOD)'),
    h('div', { class: 'chips' }, lodBtns),
    h('div', { class: 'note' }, 'В авто-режиме уровень выбирается по тому, какую долю экрана занимает растение, — так же, как LODGroup в Unity. Пока двигаешь ползунок, крупное растение временно упрощается, чтобы всё шло плавно.'),
    h('div', { class: 'sec' }, 'Опора'),
    h('label', { class: 'tg' }, h('input', { type: 'checkbox', checked: S.wall, onchange: e => {
      S.wall = e.target.checked; S.meshDirty = true; updateBounds(); viewer.fit();
      try { localStorage.setItem('plantforge.wall', S.wall ? '1' : '0'); } catch (err) { /* приватный режим */ }
    } }), h('span', { class: 'sw' }), h('span', null, 'Стена-опора позади растения')),
    h('div', { class: 'note' }, 'Лазающие растения (параметр «Цепкость» у оси) цепляются за стену и расползаются по ней, а без опоры стелются по полу. Для них стена включается сама. Остальные растения просто в неё упираются. В игре опорами станут подставки, стены и предметы.'),
    h('div', { class: 'sec' }, 'Качество'),
    h('div', { class: 'chips' }, detBtns),
    h('div', { class: 'note' }, 'Множитель детализации для всех уровней: меньше — легче и грубее, больше — тяжелее и глаже. Влияет только на число полигонов, вид растения не меняется.'),
    h('button', { class: 'btn', onclick: () => { close(); viewer.fit(); } }, icon('expand'), 'Показать растение целиком'),
    h('div', { class: 'note' }, 'Управление: один палец — вращать, два — приблизить и сдвинуть вверх-вниз, двойное касание — показать целиком.'),
    h('div', { class: 'note dim' }, 'Plant Forge 0.3 · формат вида plant-forge/species@1')));
}
