// node tools/grid.cjs "<query>" out.png — снимок сетки tools/grid.html
const { chromium } = require('/opt/npm-tools/node_modules/playwright');
(async () => {
  const [, , query, out] = process.argv;
  const browser = await chromium.launch({ executablePath: '/usr/bin/google-chrome', args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  const page = await browser.newPage({ viewport: { width: 1400, height: 1000 }, deviceScaleFactor: 1 });
  page.on('console', m => { if (!/favicon|404/.test(m.text())) console.log('console:', m.text()); });
  page.on('pageerror', e => console.log('pageerror:', e.message));
  await page.goto('http://localhost:8123/tools/grid.html?' + query);
  await page.waitForFunction(() => document.title === 'done', null, { timeout: 240000 }).catch(() => console.log('timeout'));
  const el = await page.$('#out');
  await el.screenshot({ path: out });
  await browser.close();
})();
