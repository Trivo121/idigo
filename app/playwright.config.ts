import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: './tests',
  fullyParallel: true,
  workers: 3,
  timeout: 20_000,
  expect: { timeout: 4_000 },
  reporter: 'line',
  use: { baseURL: 'http://127.0.0.1:4173', viewport: { width: 1280, height: 800 }, trace: 'off' },
  // Tests the finished build with the mock backend, the same files the demo uses.
  webServer: { command: 'npx vite build --logLevel error && npx vite preview --host 127.0.0.1 --port 4173 --strictPort', url: 'http://127.0.0.1:4173', reuseExistingServer: false },
});
