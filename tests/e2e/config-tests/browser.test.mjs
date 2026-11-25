import { test } from 'node:test';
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
