import { request } from '@playwright/test';
import { requireOwnedRunner, checkReady, validateSettings } from './guard.mjs';
export default async function setup() {
  requireOwnedRunner(process.env);
  const target=validateSettings(process.env);
  const api=await request.newContext({ ignoreHTTPSErrors:true });
  try {
    const response=await api.get(target.url+'/__e2e/ready');
    if (!response.ok()) throw Error('E2E host not ready');
    checkReady(await response.json(),target.run,process.env.MC360_E2E_NONCE,Number(process.env.MC360_E2E_PID));
  } finally { await api.dispose(); }
}
