import { test } from 'node:test';
import assert from 'node:assert/strict';
import { cleanupOwned,finalExitCode } from '../cleanup.mjs';
function fixture() {
 const calls=[];
 return {calls,options:{browser:{close:async()=>{calls.push('browser');}},
  host:{pid:123,exitCode:null,signalCode:null,kill:()=>{calls.push('host');return true;}},
  logs:[1,2],auth:'private',profiles:['ADMIN','CAJA'],
  closeFile:id=>calls.push('log'+id),removeFile:p=>calls.push(p)}};
}
test('browser failure does not block host or session cleanup',async()=>{
 const {calls,options}=fixture();options.browser.close=async()=>{throw Error('secret must not appear');};
 const errors=await cleanupOwned(options);
 assert.equal(errors[0].stage,'browser');assert.equal(calls.length,5);
 assert.equal(calls[0],'host');assert.ok(!JSON.stringify(errors).includes('secret'));
});
test('host failure does not block file cleanup',async()=>{
 const {calls,options}=fixture();options.host.kill=()=>{throw Error();};
 assert.equal((await cleanupOwned(options))[0].stage,'host');assert.equal(calls.length,5);
});
test('each descriptor and session cleanup is independent',async()=>{
 const {calls,options}=fixture();
 options.closeFile=id=>{calls.push(id);throw Error();};
 options.removeFile=p=>{calls.push(p);throw Error();};
 assert.equal((await cleanupOwned(options)).length,4);assert.equal(calls.length,6);
});
test('already exited child is not killed',async()=>{
 const {calls,options}=fixture();options.host.exitCode=0;
 assert.deepEqual(await cleanupOwned(options),[]);assert.ok(!calls.includes('host'));
});
test('missing session is harmless; evidence paths are never removed',async()=>{
 const {options}=fixture();const removed=[];options.removeFile=p=>{removed.push(p);throw Object.assign(Error(),{code:'ENOENT'});};
 assert.deepEqual(await cleanupOwned(options),[]);
 assert.equal(removed.length,2);assert.ok(removed.every(p=>/ADMIN.json$|CAJA.json$/.test(p)));
});
test('original failure code survives cleanup errors',()=>assert.equal(finalExitCode(7,[{}]),7));
test('cleanup failure cannot be reported as success',()=>assert.equal(finalExitCode(0,[{}]),1));
test('success remains success when cleanup succeeds',()=>assert.equal(finalExitCode(0,[]),0));