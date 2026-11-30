// node tools/shotpage.cjs "<url path+query>" out.png [w] [h] [dpr] — снимок всей страницы
const { chromium } = require('/opt/npm-tools/node_modules/playwright');
(async () => {
  const [, , path, out, w, h, dpr, wait] = process.argv;
  const browser = await chromium.launch({ executablePath: '/usr/bin/google-chrome', args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  const page = await browser.newPage({ viewport: { width: +(w || 390), height: +(h || 760) }, deviceScaleFactor: +(dpr || 2) });
  page.on('console', m => { if (!/favicon|404/.test(m.text())) console.log('console:', m.text()); });
  page.on('pageerror', e => console.log('pageerror:', e.message));
  await page.goto('http://localhost:8123/' + path);
  await page.waitForFunction(() => document.title === 'done', null, { timeout: 120000 }).catch(() => console.log('timeout waiting'));
  if (wait) await page.waitForTimeout(+wait);
  await page.screenshot({ path: out });
  await browser.close();
})();
