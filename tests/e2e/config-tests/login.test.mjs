import {test} from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import {chromium} from '@playwright/test';
import {submitLogin} from '../login.mjs';
test('accessible login selectors match real Razor form UTF-8 without network',async()=>{
 const razor=fs.readFileSync(new URL('../../../Views/Account/Login.cshtml',import.meta.url),'utf8');
 const form=razor.match(/<form[\s\S]*?<\/form>/)[0];
 const browser=await chromium.launch();
 try {
  const page=await browser.newPage();await page.route('**/*',r=>r.abort());
  await page.setContent(form);
  await page.evaluate(()=>document.querySelector('form').addEventListener('submit',e=>{e.preventDefault();document.body.dataset.submitted='yes';}));
  await submitLogin(page,{Username:'fixture',Password:'fake-only'});
  assert.equal(await page.locator('#password').inputValue(),'fake-only');
  assert.equal(await page.locator('body').getAttribute('data-submitted'),'yes');
 } finally {await browser.close();}
});