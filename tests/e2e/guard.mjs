import net from 'node:net';
export function validateSettings(env) {
  const run = env.MC360_E2E_RUN_ID;
  if (!/^[a-f0-9]{32}$/.test(run ?? '') || /^0{32}$/.test(run)) throw Error('Invalid E2E GUID');
  const url = new URL(env.MC360_E2E_URL);
  if (url.protocol !== 'https:' || url.hostname !== 'localhost' || !url.port || Number(url.port)<1024 ||
      ['7175','5190'].includes(url.port) || url.pathname !== '/' || url.search || url.hash || url.username || url.password)
    throw Error('Invalid E2E origin');
  // Preliminary gate only: the host parses and validates the complete SQL connection and persisted marker.
  const cs = env.MC360_E2E_CONNECTION ?? '';
  if (!cs.includes(`Database=MecaniCar360_E2E_${run};`) || !cs.includes('Server=BOOK-JKTL5UI49E\\CABRALPEDRO;'))
    throw Error('Invalid E2E target');
  return { run, url:url.origin, database:`MecaniCar360_E2E_${run}` };
}
export async function requireFreePort(url) {
  const port=Number(new URL(url).port);
  for (const host of ['127.0.0.1','::1']) await new Promise((resolve,reject)=>{
    const server=net.createServer(); server.once('error',reject);
    server.listen(port,host,()=>server.close(resolve));
  });
}
export function checkReady(value, run, nonce, pid) {
  if (value?.runId !== run || value?.nonce !== nonce || value?.pid !== pid) throw Error('Unowned E2E server');
}
export function requireOwnedRunner(env) {
  if (env.MC360_E2E_EXECUTE !== '1' || !/^[a-f0-9]{32}$/.test(env.MC360_E2E_NONCE ?? '') ||
      !/^\d+$/.test(env.MC360_E2E_PID ?? '')) throw Error('Use validar-e2e.ps1; direct execution is disabled');
}
