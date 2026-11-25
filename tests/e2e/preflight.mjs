import { chromium } from '@playwright/test';
import { validateSettings, requireFreePort } from './guard.mjs';
async function main(){
 const target=validateSettings(process.env);
 await requireFreePort(target.url);
 const browser=await chromium.launch();
 try { console.log('E2E_CHROMIUM_AND_PORT_OK; no external navigation'); }
 finally { await browser.close(); }
}
main().catch(error=>{console.error('E2E_PREFLIGHT_STOP '+error.constructor.name);process.exitCode=1;});
