import { defineConfig } from '@playwright/test';

export default defineConfig({
  testDir: '.',
  testMatch: 'startup.spec.ts',
  use: {
    baseURL: 'http://localhost:5101',
    browserName: 'chromium',
    launchOptions: process.env.KHABARWA_CHROMIUM_PATH
      ? { executablePath: process.env.KHABARWA_CHROMIUM_PATH }
      : undefined,
  },
  webServer: [
    {
      command: 'dotnet run --project ../../src/Khabarwa.Api -c Release --no-build --launch-profile http',
      url: 'http://localhost:5100/health/live',
    },
    {
      command: 'dotnet run --project ../../src/Khabarwa.UI -c Release --no-build --launch-profile http',
      url: 'http://localhost:5101',
    },
  ],
});
