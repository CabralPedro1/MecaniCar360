import fs from 'node:fs';
import path from 'node:path';

// Each step is isolated. Only the child object and exact session files owned by this run.
export async function cleanupOwned({browser, host, logs, auth, profiles, closeFile=fs.closeSync, removeFile=fs.unlinkSync}) {
  const errors=[];
  async function attempt(stage, action) {
    try { await action(); }
    catch(error) { errors.push({stage,type:error?.constructor?.name ?? 'Error'}); }
  }
  if(browser) await attempt('browser',()=>browser.close());
  if(host?.pid && host.exitCode===null && host.signalCode===null)
    await attempt('host',()=>{if(!host.kill()) throw Error('Owned child termination rejected');});
  for(const fd of logs) await attempt('log',()=>closeFile(fd));
  for(const profile of profiles) await attempt('session',()=>{
    try { removeFile(path.join(auth,profile+'.json')); }
    catch(error) { if(error.code!=='ENOENT') throw error; }
  });
  return errors;
}
export function finalExitCode(originalCode, cleanupErrors) {
  return originalCode!==0 ? originalCode : cleanupErrors.length ? 1 : 0;
}