import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir: './tests/browser',
  timeout: 30_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  retries: process.env.CI ? 1 : 0,
  workers: 1,
  reporter: process.env.CI ? [['line'], ['html', { outputFolder: 'artifacts/playwright-report', open: 'never' }]] : 'list',
  outputDir: 'artifacts/playwright-results',
  use: {
    baseURL: 'http://127.0.0.1:5080',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure'
  },
  webServer: {
    command: 'dotnet run -c Release --no-build --project PantryTracker.App.csproj --urls http://127.0.0.1:5080',
    url: 'http://127.0.0.1:5080/login',
    reuseExistingServer: !process.env.CI,
    timeout: 120_000
  },
  projects: [{ name: 'mobile-chromium', use: { ...devices['Pixel 5'] } }]
});
