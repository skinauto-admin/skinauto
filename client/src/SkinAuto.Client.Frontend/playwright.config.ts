import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './e2e',
  timeout: 45000,
  fullyParallel: false,
  workers: 1,
  reporter: [['list']],
  webServer: {
    command: 'npx rsbuild preview --port 4180',
    url: 'http://localhost:4180',
    reuseExistingServer: false,
    timeout: 90000
  },
  use: {
    baseURL: 'http://localhost:4180'
  }
});
