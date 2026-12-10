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

test('superadmin manages categories and navigates dependent region selectors', async ({ page }) => {
  const id = '00000000-0000-4000-1000-000000000001';
  const divisionId = '00000000-0000-4000-2000-000000000001';
  const session = {
    accessToken: 'test-admin-access', refreshToken: 'test-admin-refresh',
    accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
    user: { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'admin@example.test', displayName: 'Admin', role: 'SuperAdmin' }
  };
  await page.route('**/api/v1/auth/login', route => route.fulfill({ json: session }));
  await page.route('**/api/v1/auth/refresh', route => route.fulfill({ json: session }));
  let categories = [{ id: '00000000-0000-4000-7000-000000000001', name: 'Politics', nameHindi: 'राजनीति', slug: 'politics', isActive: true, sortOrder: 1 }];
  await page.route('**/api/v1/admin/masters/categories', async route => {
    if (route.request().method() === 'POST') {
      const body = route.request().postDataJSON();
      categories.push({ id: '00000000-0000-4000-7000-000000000002', ...body });
      await route.fulfill({ status: 201, json: categories.at(-1) });
    } else await route.fulfill({ json: categories });
  });
  await page.route('**/api/v1/admin/masters/regions/**', route => {
    const url = new URL(route.request().url());
    const level = url.pathname.split('/').at(-1);
    const region = (id: string, parentId: string | null, name: string, nameHindi: string, slug: string) => ({ id, parentId, name, nameHindi, slug, isActive: true });
    const result = level === 'State' ? [region(id, null, 'Bihar', 'बिहार', 'bihar')]
      : level === 'Division' && url.searchParams.get('parentId') === id ? [region(divisionId, id, 'Patna', 'पटना', 'patna')]
      : level === 'District' && url.searchParams.get('parentId') === divisionId ? [region('00000000-0000-4000-3000-000000000001', divisionId, 'Nalanda', 'नालंदा', 'nalanda')] : [];
    return route.fulfill({ json: result });
  });
  await page.goto('/login');
  await page.getByLabel('Email address').fill('admin@example.test');
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/admin\/dashboard$/);
  await page.getByRole('navigation', { name: 'Editorial navigation' }).getByRole('link', { name: 'News categories' }).click();
  await expect(page.getByRole('cell', { name: 'Politics', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Add category' }).click();
  await expect(page.getByRole('dialog', { name: 'Add category' })).toBeVisible();
  await page.getByLabel('English name').fill('Science');
  await page.getByLabel('Hindi name').fill('विज्ञान');
  await page.getByLabel('Slug', { exact: true }).fill('science');
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.getByRole('cell', { name: 'Science', exact: true })).toBeVisible();
  await page.getByRole('link', { name: 'Regions', exact: true }).click();
  await expect(page.getByRole('cell', { name: 'Bihar', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'District', exact: true }).click();
  await page.getByLabel('State', { exact: true }).selectOption(id);
  await page.getByLabel('Division', { exact: true }).selectOption(divisionId);
  await expect(page.getByRole('cell', { name: 'Nalanda', exact: true })).toBeVisible();
});

test('admin dashboard shows API metrics and responsive navigation', async ({ page }) => {
  const session = {
    accessToken: 'test-admin-access', refreshToken: 'test-admin-refresh',
    accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
    user: { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'admin@example.test', displayName: 'Admin', role: 'SuperAdmin' }
  };
  await page.route('**/api/v1/auth/login', route => route.fulfill({ json: session }));
  await page.route('**/api/v1/editorial/overview', route => route.fulfill({ json: { states: 1, divisions: 9, districts: 38, categories: 14, activeStaff: 2, inactiveStaff: 0 } }));
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: session.user }));
  await page.route('**/api/v1/account/profile', route => route.fulfill({ json: { ...session.user, displayName: route.request().postDataJSON().displayName } }));
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.goto('/login');
  await page.getByLabel('Email address').fill('admin@example.test');
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Admin dashboard' })).toBeVisible();
  await expect(page.getByText('38', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Toggle sidebar' }).click();
  await expect(page.getByRole('button', { name: 'Toggle sidebar' })).toHaveAttribute('aria-expanded', 'false');
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Open navigation' }).click();
  await expect(page.getByRole('button', { name: 'Open navigation' })).toHaveAttribute('aria-expanded', 'true');
  await page.getByRole('link', { name: 'My profile' }).click();
  await expect(page.getByRole('heading', { name: 'My profile' })).toBeVisible();
  await expect(page.getByText('admin@example.test', { exact: true })).toBeVisible();
  await page.getByLabel('Display name').fill('Updated Admin');
  await page.getByRole('button', { name: 'Save profile' }).click();
  await expect(page.getByRole('heading', { name: 'Updated Admin' })).toBeVisible();
  await expect(page.getByText('Profile updated.', { exact: true })).toBeVisible();
});
