import { defineConfig } from '@playwright/test';
export default defineConfig({
  testDir: './specs', workers: 1, fullyParallel: false, retries: 0,
  forbidOnly: true, timeout: 45_000,
  globalSetup: './setup.ts',
  outputDir: process.env.MC360_E2E_OUTPUT ? `${process.env.MC360_E2E_OUTPUT}/attachments` : '../../artifacts/e2e/not-started/attachments',
  reporter: [['list'], ['html', { outputFolder: `${process.env.MC360_E2E_OUTPUT ?? '../../artifacts/e2e/not-started'}/html`, open: 'never' }],
    ['json', { outputFile: `${process.env.MC360_E2E_OUTPUT ?? '../../artifacts/e2e/not-started'}/results.json` }]],
  use: { baseURL: process.env.MC360_E2E_URL, browserName: 'chromium',
    ignoreHTTPSErrors: true, locale: 'es-AR', timezoneId: 'America/Argentina/Buenos_Aires',
    screenshot: 'only-on-failure', trace: 'retain-on-failure', video: 'off' },
  projects: [{ name: 'chromium', use: { viewport: { width: 1366, height: 768 } } }],
});
