import fs from 'node:fs';
import { submitLogin } from './login.mjs';
import { cleanupOwned, finalExitCode } from './cleanup.mjs';
import path from 'node:path';
import https from 'node:https';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { validateSettings, requireFreePort, checkReady } from './guard.mjs';
import { chromium } from '@playwright/test';
async function main() {
const dir=path.dirname(fileURLToPath(import.meta.url));
const repo=path.resolve(dir,'../..');
const contentRoot=process.env.MC360_E2E_CONTENT_ROOT ?? repo;
const mode=process.argv[2];
const target=validateSettings(process.env);
const nonce=process.env.MC360_E2E_NONCE;
const auth=process.env.MC360_E2E_AUTH;
if(!['Rapido','Circuito','Completo','Visual'].includes(mode) || !/^[a-f0-9]{32}$/.test(nonce??'') || !auth)
  throw Error('Use the PowerShell runner');
const output=process.env.MC360_E2E_OUTPUT ?? path.join(repo,'artifacts','e2e',target.run,nonce);
fs.mkdirSync(output,{recursive:true});
const hostDll=process.env.MC360_E2E_HOST_DLL ?? path.join(repo,'tests/MecaniCar360.E2EHost/bin/CierreB/net8.0/MecaniCar360.E2EHost.dll');
if(!fs.existsSync(hostDll)) throw Error('Build E2EHost first');
const credsPath=path.resolve(process.env.MC360_E2E_CREDENTIALS??'');
if(credsPath.toLowerCase().startsWith(repo.toLowerCase()+path.sep)) throw Error('Credentials must be outside repository');
const credentials=JSON.parse(fs.readFileSync(credsPath,'utf8'));
const profiles=['ADMIN','CAJA','MECANICO','STOCK','CLIENTE_A','CLIENTE_B'];
if(credentials.length!==6 || profiles.some(p=>credentials.filter(c=>c.Profile===p && c.Username && c.Password).length!==1))
  throw Error('Invalid credential manifest');
await requireFreePort(target.url);
const hostEnv={};
for(const key of ['PATH','SystemRoot','WINDIR','COMSPEC','TEMP','TMP','USERPROFILE','APPDATA','LOCALAPPDATA','DOTNET_ROOT'])
 if(process.env[key]) hostEnv[key]=process.env[key];
Object.assign(hostEnv,{MC360_E2E_RUN_ID:target.run,MC360_E2E_CONNECTION:process.env.MC360_E2E_CONNECTION,
 MC360_E2E_WORK:output,MC360_E2E_URL:target.url,MC360_E2E_NONCE:nonce,MC360_E2E_REPO:contentRoot,MC360_E2E_EXECUTE:'1',
 MC360_CONCURRENCY_EXECUTE:'0',MC360_INTEGRATION_12C1:'0'});
const logs=['host-stdout.log','host-stderr.log'].map(n=>fs.openSync(path.join(output,n),'wx'));
const host=spawn(process.env.MC360_E2E_DOTNET ?? 'dotnet',[hostDll],{cwd:contentRoot,env:hostEnv,stdio:['ignore',...logs],windowsHide:true});
let hostError=false; host.on('error',()=>{hostError=true;});
let code=1; let executionCode=null;
function ready(){return new Promise((resolve,reject)=>{
 const req=https.get(target.url+'/__e2e/ready',{rejectUnauthorized:false,timeout:1500},res=>{
  let data='';res.on('data',b=>data+=b);res.on('end',()=>{try{if(res.statusCode!==200)throw Error();resolve(JSON.parse(data));}catch{reject(Error('Not ready'));}});
 }); req.on('timeout',()=>req.destroy());req.on('error',reject);
});}
let browser;
try {
 let ok=false;
 for(let i=0;i<60;i++){
  if(hostError || host.exitCode!==null)throw Error('Owned host stopped');
  try { const value=await ready();checkReady(value,target.run,nonce,host.pid);ok=true;break; } catch { await new Promise(r=>setTimeout(r,500)); }
 }
 if(!ok)throw Error('Owned host readiness failed');
 // Separate browser before Playwright Test: no trace, video, screenshots or credentials in reports.
 browser=await chromium.launch();
 const destinations={ADMIN:'/Dashboard/Index',CAJA:'/Inicio/Caja',MECANICO:'/Inicio/Mecanico',STOCK:'/Inicio/Stock',CLIENTE_A:'/PortalCliente/Index',CLIENTE_B:'/PortalCliente/Index'};
 for(const credential of credentials){
  const context=await browser.newContext({ignoreHTTPSErrors:true});
  let loginError;
  try {
   const page=await context.newPage();await page.goto(target.url+'/Account/Login');
   await submitLogin(page,credential);
   await page.waitForURL(url=>url.pathname.toLowerCase()===destinations[credential.Profile].toLowerCase());
   fs.writeFileSync(path.join(auth,credential.Profile+'.json'),JSON.stringify(await context.storageState()),{flag:'wx'});
  } catch(error) { loginError=error; throw error; }
  finally {
   try { await context.close(); }
   catch(error) {
    console.error('E2E_CLEANUP context '+error.constructor.name);
    if(!loginError) throw error;
   }
  }
 }
 await browser.close();browser=undefined;
 const args=[path.join(dir,'node_modules/@playwright/test/cli.js'),'test','--config',path.join(dir,'playwright.config.ts')];
 if(mode!=='Completo')args.push('--grep',({Rapido:'@rapido',Circuito:'@circuito',Visual:'@visual'})[mode]);
 const testEnv={...process.env,MC360_E2E_EXECUTE:'1',MC360_E2E_PID:String(host.pid),MC360_E2E_OUTPUT:output};
 const runner=spawn(process.execPath,args,{cwd:dir,env:testEnv,stdio:'inherit',windowsHide:true});
 code=await new Promise(resolve=>{runner.on('error',()=>resolve(1));runner.on('exit',value=>resolve(value??1));});
 executionCode=code;
 const report=JSON.parse(fs.readFileSync(path.join(output,'results.json'),'utf8'));
 if(!report.stats.expected)code=2;
 fs.writeFileSync(path.join(output,'summary.json'),JSON.stringify({run:target.run,mode,code,stats:report.stats}),{flag:'wx'}); // An all-skipped future suite is never a successful validation.
} catch(error) {
 console.error('E2E_STOP '+error.constructor.name+'; inspect private host metadata logs.');code=executionCode && executionCode!==0 ? executionCode : 1;
} finally {
 const originalCode=code;
 console.log('E2E_EXECUTION_CODE '+executionCode+'; ORIGINAL_CODE '+originalCode);
 const cleanupErrors=await cleanupOwned({browser,host,logs,auth,profiles});
 try {
  fs.writeFileSync(path.join(output,'execution-state.json'),
   JSON.stringify({executionCode,originalCode,cleanupErrors,finalCode:finalExitCode(originalCode,cleanupErrors)}),{flag:'wx'});
 } catch {
  cleanupErrors.push({stage:'execution-state',type:'EvidenceWriteError'});
 }
 for(const failure of cleanupErrors) console.error('E2E_CLEANUP '+failure.stage+' '+failure.type);
 code=finalExitCode(originalCode,cleanupErrors);
}
process.exitCode=code;

}
main().catch(error=>{ console.error("E2E_STOP "+error.constructor.name+"; no sensitive details logged.");process.exitCode=1; });
