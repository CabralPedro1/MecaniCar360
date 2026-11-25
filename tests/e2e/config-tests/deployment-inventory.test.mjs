import {test} from 'node:test';
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
test('PowerShell inventory: changed/extra/missing/duplicate files rejected; no SQL or ACL',()=>{
 const script=fileURLToPath(new URL('./verify-inventory.ps1',import.meta.url));
 const result=spawnSync('powershell.exe',['-NoProfile','-File',script],{encoding:'utf8'});
 assert.equal(result.status,0,result.stderr);
 assert.match(result.stdout,/INVENTORY_REGRESSIONS_OK/);
});