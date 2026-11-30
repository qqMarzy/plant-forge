// ============================================================================
//  Plant Forge · хранение: рабочий вид, «мои виды», экспорт и импорт файла
// ============================================================================
import { FORMAT, TYPES, newId, walkParts } from '../core/schema.js';

const KEY_CUR = 'plantforge.current.v1';
const KEY_LIB = 'plantforge.library.v1';

const read = k => { try { return JSON.parse(localStorage.getItem(k)); } catch (e) { return null; } };
const write = (k, v) => { try { localStorage.setItem(k, JSON.stringify(v)); return true; } catch (e) { return false; } };

export const loadCurrent = () => read(KEY_CUR);
export const saveCurrent = data => write(KEY_CUR, data);

export function listLibrary() { return (read(KEY_LIB) || []).sort((a, b) => b.saved - a.saved); }
export function saveToLibrary(species, libId) {
  const lib = read(KEY_LIB) || [];
  const id = libId && lib.some(e => e.id === libId) ? libId : 'my-' + newId('s');
  const entry = { id, name: species.name, saved: Date.now(), species };
  const i = lib.findIndex(e => e.id === id);
  if (i >= 0) lib[i] = entry; else lib.push(entry);
  return write(KEY_LIB, lib) ? id : null;
}
export function deleteFromLibrary(id) { write(KEY_LIB, (read(KEY_LIB) || []).filter(e => e.id !== id)); }

// проверка и починка вида, пришедшего из файла
export function validate(sp) {
  if (!sp || typeof sp !== 'object') throw new Error('Это не похоже на файл вида');
  if (!sp.root || sp.root.type !== 'axis') throw new Error('В файле нет корневой оси (root)');
  const seen = new Set();
  walkParts(sp.root, p => {
    if (!TYPES[p.type]) throw new Error('Неизвестный тип части: ' + p.type);
    if (!p.id || seen.has(p.id)) p.id = newId(p.type[0]);
    seen.add(p.id);
    if (!p.params || typeof p.params !== 'object') p.params = {};
    if (!Array.isArray(p.children)) p.children = [];
    if (!p.name) p.name = TYPES[p.type].label;
    p.children = p.children.filter(c => TYPES[p.type].children.includes(c.type));
  });
  sp.format = FORMAT;
  if (!sp.name) sp.name = 'Без названия';
  return sp;
}
export function parseImport(text) { return validate(JSON.parse(text)); }

export const slug = s => (s || 'plant').toLowerCase().replace(/[^a-zа-яё0-9]+/gi, '-').replace(/^-|-$/g, '') || 'plant';

export function exportText(species) {
  const out = Object.assign({ format: FORMAT }, species, { exported: new Date().toISOString() });
  return JSON.stringify(out, null, 1);
}
export function downloadFile(species) {
  const blob = new Blob([exportText(species)], { type: 'application/json' });
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = slug(species.name) + '.plant.json';
  document.body.appendChild(a); a.click();
  setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 1000);
}
