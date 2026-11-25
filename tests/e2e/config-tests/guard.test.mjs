import { test } from 'node:test';
import assert from 'node:assert/strict';
import { validateSettings,checkReady,requireOwnedRunner } from '../guard.mjs';
const run='1234567890abcdef1234567890abcdef';
const good={MC360_E2E_RUN_ID:run,MC360_E2E_URL:'https://localhost:7275',MC360_E2E_CONNECTION:`Server=BOOK-JKTL5UI49E\\CABRALPEDRO;Database=MecaniCar360_E2E_${run};Integrated Security=True;`};
test('accept explicit isolated target',()=>assert.equal(validateSettings(good).run,run));
for(const db of ['MecaniCar360','MecaniCar360_Concurrency_'+run,'MecaniCar360_E2E_other'])
 test('reject '+db,()=>assert.throws(()=>validateSettings({...good,MC360_E2E_CONNECTION:good.MC360_E2E_CONNECTION.replace('MecaniCar360_E2E_'+run,db)})));
for(const url of ['http://localhost:7275','https://localhost:7175','https://example.com:7275','https://localhost:7275/path'])
 test('reject origin '+url,()=>assert.throws(()=>validateSettings({...good,MC360_E2E_URL:url})));
test('reject GUID mismatch',()=>assert.throws(()=>validateSettings({...good,MC360_E2E_RUN_ID:'wrong'})));
test('reject unowned host',()=>assert.throws(()=>checkReady({runId:run,nonce:'other',pid:4},run,'nonce',4)));
test('accept owned host',()=>assert.doesNotThrow(()=>checkReady({runId:run,nonce:'nonce',pid:4},run,'nonce',4)));
test('reject direct execution',()=>assert.throws(()=>requireOwnedRunner({})));
