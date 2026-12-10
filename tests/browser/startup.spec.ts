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

test('anonymous editorial route requires sign in', async ({ page }) => {
  await page.goto('/admin/dashboard');
  await expect(page).toHaveURL(/\/login$/);
  await expect(page.getByRole('heading', { name: 'Editorial sign in' })).toBeVisible();
});

test('backoffice session restores on reload and cannot access admin routes', async ({ page }) => {
  const session = {
    accessToken: 'test-browser-access-token',
    refreshToken: 'test-browser-refresh-token',
    accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
    user: { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'staff@example.test', displayName: 'Test staff', role: 'BackOfficeUser' }
  };
  await page.route('**/api/v1/auth/login', route => route.fulfill({ json: session }));
  await page.route('**/api/v1/auth/refresh', route => route.fulfill({ json: { ...session, refreshToken: 'rotated-test-token' } }));
  await page.route('**/api/v1/auth/logout', route => route.fulfill({ status: 204 }));
  await page.goto('/login');
  await page.getByLabel('Email address').fill('staff@example.test');
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/backoffice\/dashboard$/);
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Backoffice dashboard' })).toBeVisible();
  await page.goto('/admin/dashboard');
  await expect(page.getByRole('heading', { name: 'Access denied' })).toBeVisible();
  await page.goto('/backoffice/dashboard');
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page).toHaveURL(/\/login$/);
});
