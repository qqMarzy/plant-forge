// node tools/ui.cjs <scenario> — снимки редактора на экране телефона
const { chromium } = require('/opt/npm-tools/node_modules/playwright');
const scen = process.argv[2] || 'home';
const W = +(process.argv[3] || 390), H = +(process.argv[4] || 844);
(async () => {
  const browser = await chromium.launch({ executablePath: '/usr/bin/google-chrome', args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  const ctx = await browser.newContext({ viewport: { width: W, height: H }, deviceScaleFactor: 2, hasTouch: true, isMobile: W < 700 });
  const page = await ctx.newPage();
  const errs = [];
  page.on('console', m => { const t = m.text(); if (!/favicon|404|GPU stall|GL Driver/.test(t)) console.log('console:', t); });
  page.on('pageerror', e => { errs.push(e.message); console.log('pageerror:', e.message); });
  await page.goto('http://localhost:8123/index.html');
  await page.waitForFunction(() => window.__ready, null, { timeout: 60000 });
  await page.waitForTimeout(1200);
  const shot = async name => { await page.waitForTimeout(500); await page.screenshot({ path: `/home/claude/shots/ui-${name}.png` }); console.log('shot', name); };
  if (scen === 'home') await shot('home');
  if (scen === 'info') {
    await page.waitForTimeout(1500);
    await page.evaluate(() => { const p = document.querySelector('#panel'); p.scrollTop = p.scrollHeight; });
    await shot('info');
  }
  if (scen === 'settings') { await page.click('#top .ibtn >> nth=-1'); await shot('settings'); }
  if (scen === 'tree') {
    await page.evaluate(() => { localStorage.clear(); });
    await page.click('#top .ibtn >> nth=0'); await page.waitForTimeout(300);
    await page.click('text=Деревце'); await page.waitForTimeout(2500); await shot('tree');
  }
  if (scen === 'part') {
    await page.click('.node >> nth=2'); await shot('part');
    await page.click('.gh >> text=Размер и форма').catch(() => {});
    await shot('part-form');
  }
  if (scen === 'fx') {
    await page.click('.node >> nth=2');
    await page.click('.prm .fx >> nth=0'); await shot('fx');
    await page.evaluate(() => document.querySelector('#panel').scrollTo(0, 300)); await shot('fx2');
  }
  if (scen === 'lib') { await page.click('#top .ibtn >> nth=0'); await shot('lib'); }
  if (scen === 'vine') {
    await page.evaluate(() => { localStorage.clear(); });
    await page.click('#top .ibtn >> nth=0'); await page.waitForTimeout(300);
    await page.click('.li >> text=Виноградная лоза'); await page.waitForTimeout(4000); await shot('vine');
  }
  if (scen === 'add') { await page.click('.node .add >> nth=0'); await shot('add'); }
  if (scen === 'presets') {
    const names = ['Ромашка', 'Злак', 'Эхеверия', 'Кактус', 'Томат', 'Деревце'];
    for (const n of names) {
      await page.click('#top .ibtn >> nth=0'); await page.waitForTimeout(300);
      await page.click(`.li >> text=${n}`); await page.waitForTimeout(900);
      await shot('p-' + n);
    }
  }
  if (scen === 'curve') {
    await page.click('.node >> nth=2');
    await page.evaluate(() => {
      const row = [...document.querySelectorAll('.prm')].find(r => (r.querySelector('.lab') || {}).textContent === 'Длина');
      row.querySelector('.fx').click();
    });
    await page.waitForTimeout(300);
    await page.evaluate(() => { const c = document.querySelector('.curve'); if (c) c.scrollIntoView({ block: 'center' }); });
    await shot('curve');
  }
  if (scen === 'hint') {
    await page.click('.node >> nth=2');
    await page.click('.lab .hint-i >> nth=0'); await shot('hint');
  }
  if (scen === 'edit') {
    // открыть «Листья», подвинуть «Длину», проверить что растение пересобралось, отменить
    await page.click('.node >> nth=2');
    const before = await page.evaluate(() => document.querySelector('.chip').textContent);
    await page.evaluate(() => {
      const row = [...document.querySelectorAll('.prm')].find(r => (r.querySelector('.lab') || {}).textContent === 'Длина');
      const inp = row.querySelector('input[type=range]');
      inp.dispatchEvent(new PointerEvent('pointerdown'));
      inp.value = 900; inp.dispatchEvent(new Event('input'));
      inp.dispatchEvent(new Event('change'));
    });
    await page.waitForTimeout(800);
    await shot('edit');
    const after = await page.evaluate(() => document.querySelector('.chip').textContent);
    const undoOn = await page.evaluate(() => !document.querySelector('[aria-label="Отменить"]').disabled);
    console.log('chip before:', before, '| after:', after, '| undo enabled:', undoOn);
    await page.click('[aria-label="Отменить"]'); await page.waitForTimeout(600);
    console.log('after undo:', await page.evaluate(() => document.querySelector('.chip').textContent));
    const saved = await page.evaluate(() => localStorage.getItem('plantforge.current.v1') !== null);
    console.log('autosaved:', saved);
  }
  if (scen === 'grow') {
    await page.click('.ov.bottom .rbtn >> nth=0'); await page.waitForTimeout(6000); await shot('grow');
  }
  console.log(errs.length ? 'ERRORS: ' + errs.length : 'no page errors');
  await browser.close();
})();
