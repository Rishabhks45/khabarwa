import { expect, test } from '@playwright/test';

test('the WASM app loads, calls API and applies compiled Tailwind', async ({ page }) => {
  const api = page.waitForResponse(response =>
    response.url() === 'http://localhost:5100/health/live'
    && response.request().method() === 'GET');
  await page.goto('/');
  expect((await api).ok()).toBe(true);
  const heading = page.getByRole('heading', { level: 1 });
  await expect(heading).toContainText('खबरवा');
  await expect(heading).toHaveCSS('font-size', '30px');
  await expect(page.getByRole('status')).toHaveText('API जुड़ी हुई है।');
});
