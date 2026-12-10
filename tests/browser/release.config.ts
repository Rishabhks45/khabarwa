import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: '.',
  testMatch: 'release.spec.ts',
  outputDir: 'release-results',
  workers: 1,
  timeout: 90_000,
  use: {
    baseURL: 'http://127.0.0.1:5199',
    browserName: 'chromium',
    screenshot: 'only-on-failure',
    // No traces or videos: the real fixture sign-in carries an ephemeral credential.
    trace: 'off',
    video: 'off',
  },
});
