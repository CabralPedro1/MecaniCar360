import { test as base, expect } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';
export const profiles = ['ADMIN','CAJA','MECANICO','STOCK','CLIENTE_A','CLIENTE_B'] as const;
export type Profile = typeof profiles[number];
export const test = base.extend<{ profile: Profile }>({
  profile: ['CLIENTE_A', { option: true }],
  storageState: async ({ profile }, use) => {
    const dir=process.env.MC360_E2E_AUTH;
    if (!dir) throw Error('Missing private authentication directory');
    await use(JSON.parse(fs.readFileSync(path.join(dir, profile+'.json'),'utf8')));
  },
  page: async ({ page }, use, testInfo) => {
    const errors: string[]=[];
    page.on('pageerror', error=>errors.push('pageerror:'+error.name));
    page.on('console', message=>{ if(message.type()==='error') errors.push('console:error'); });
    page.on('response', response=>{ if(response.status()>=500) errors.push('HTTP:'+response.status()); });
    await use(page);
    if(errors.length) await testInfo.attach('browser-errors', {body:errors.join('\n'),contentType:'text/plain'});
  },
});
export { expect };
