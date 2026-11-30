// node tools/gen-docs.mjs — пересобирает docs/PARAMS.md из src/core/schema.js
import { writeFileSync } from 'fs';
import { TYPES, GROUPS, paramDefs } from '../src/core/schema.js';
const glabel = Object.fromEntries(GROUPS.map(g => [g.id, g.label]));
const fmtRange = d => d.type === 'enum' ? d.options.map(o => '`' + o[0] + '`').join(', ')
  : d.type === 'bool' ? 'да / нет' : d.type === 'color' ? 'цвет #RRGGBB' : d.type === 'curve' ? 'кривая [[x,y],…]'
  : `${d.min} … ${d.max}${d.unit ? ' ' + d.unit : d.type === 'angle' ? '°' : ''}`;
const fmtDef = d => d.def === null ? '—' : typeof d.def === 'string' ? '`' + d.def + '`' : String(d.def);
let out = `# Параметры частей\n\nФайл создан автоматически из \`src/core/schema.js\` (\`node tools/gen-docs.mjs\`).\n\n` +
  `Столбец «ƒ»: **р** — можно задать разброс (\`var\`), **к** — можно задать кривую по положению на родителе (\`curve\`).\n`;
const place = paramDefs('leaf', false).filter(d => d.group === 'place');
const table = defs => '\n| Ключ | Название | Группа | Значения | По умолчанию | ƒ | Подсказка |\n|---|---|---|---|---|---|---|\n' +
  defs.map(d => `| \`${d.key}\` | ${d.label} | ${glabel[d.group]} | ${fmtRange(d)} | ${fmtDef(d)} | ${(d.vary ? 'р' : '') + (d.curve ? 'к' : '')} | ${(d.hint || '').replace(/\|/g, '/')} |`).join('\n') + '\n';
out += `\n## Расположение (у всех частей, кроме корневой)\n` + table(place);
for (const [k, T] of Object.entries(TYPES)) {
  out += `\n## ${T.label} — \`${k}\`\n\n${T.about}. Может содержать: ${T.children.length ? T.children.map(c => '`' + c + '`').join(', ') : 'ничего'}.\n` + table(T.params);
}
writeFileSync(new URL('../docs/PARAMS.md', import.meta.url), out);
console.log('docs/PARAMS.md:', out.length, 'символов');
