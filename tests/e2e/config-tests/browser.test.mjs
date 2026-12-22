import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';
import { chromium } from '@playwright/test';
test('Chromium local: render only, no host, SQL or external navigation',async()=>{
 const browser=await chromium.launch();
 try {
  const page=await browser.newPage();
  await page.route('**/*',route=>route.abort());
  await page.setContent('<main><h1>Infraestructura E2E</h1><button>Continuar</button></main>');
  assert.equal(await page.getByRole('heading',{name:'Infraestructura E2E'}).count(),1);
 } finally {await browser.close();}
});

test('Mi cuenta lateral mantiene abierto el menú en escritorio y celular', async () => {
  const browser = await chromium.launch();
  try {
    for (const width of [1440, 390]) {
      const page = await browser.newPage({ viewport: { width, height: 850 } });
      page.setDefaultTimeout(2500);
      await page.route('**/*', route => route.abort());
      await page.setContent(`
        <button id="navigationToggle" data-bs-toggle="offcanvas" data-bs-target="#navigationSidebar">Menú</button>
        <button id="mc-search"><svg><use href="#search"></use></svg></button>
        <div class="dropdown">
          <button id="miCuentaMenu" data-bs-toggle="dropdown" aria-expanded="false">Cuenta</button>
          <div class="dropdown-menu">Cerrar sesión</div>
        </div>
        <aside class="offcanvas" id="navigationSidebar" tabindex="-1">
          <button id="mc-account-link" hidden>Mi cuenta</button>
        </aside>
        <nav id="mc-mobile"></nav>
        <dialog id="mc-finder"><input id="mc-term"><div id="mc-results"></div></dialog>
      `);
      const root = new URL('../../../wwwroot/', import.meta.url);
      await page.addScriptTag({ path: fileURLToPath(new URL('lib/bootstrap/dist/js/bootstrap.bundle.min.js', root)) });
      await page.addScriptTag({ path: fileURLToPath(new URL('js/accesos.js', root)) });
      if (width === 390) {
        await page.click('#navigationToggle');
        await page.waitForSelector('#navigationSidebar.show');
      }
      await page.click('#mc-account-link');
      await page.waitForSelector('.dropdown-menu.show');
      assert.equal(await page.getAttribute('#miCuentaMenu', 'aria-expanded'), 'true');
      assert.equal(await page.locator('#navigationSidebar.show').count(), 0);
      await page.keyboard.press('Escape');
      await page.waitForSelector('.dropdown-menu.show', { state: 'detached' });
      await page.close();
    }
  } finally {
    await browser.close();
  }
});
