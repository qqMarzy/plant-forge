// node tools/shot.cjs "<query>" out.png [page]
const { chromium } = require('/opt/npm-tools/node_modules/playwright');
(async () => {
  const [, , query, out, page0, vw, vh] = process.argv;
  const browser = await chromium.launch({ executablePath: '/usr/bin/google-chrome', args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  const page = await browser.newPage({ viewport: { width: +(vw || 1600), height: +(vh || 1200) } });
  page.on('console', m => console.log('console:', m.text()));
  page.on('pageerror', e => console.log('pageerror:', e.message));
  await page.goto('http://localhost:8123/' + (page0 || 'tools/preview.html') + '?' + query);
  await page.waitForFunction(() => document.title === 'done', null, { timeout: 120000 });
  const el = await page.$('canvas');
  await el.screenshot({ path: out });
  await browser.close();
})();
