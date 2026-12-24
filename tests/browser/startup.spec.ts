import { expect, test } from '@playwright/test';

test('public homepage renders published news with Tailwind', async ({ page }) => {
  const news = { slug: 'public-news-test', title: 'बिहार समाचार परीक्षण', summary: 'परीक्षण सारांश', category: 'राजनीति', categorySlug: 'politics', district: 'पटना', districtSlug: 'patna', featuredMediaId: null, imageAlt: null, publishedAt: new Date().toISOString(), isBreakingNews: true, isFeatured: true };
  await page.route('**/api/v1/masters/categories', route => route.fulfill({ json: [] }));
  await page.route('**/api/v1/masters/regions/District', route => route.fulfill({ json: [] }));
  await page.route('**/api/v1/homepage', route => route.fulfill({ json: { featured: [news], breaking: [news], latest: [news] } }));
  await page.goto('/');
  await expect(page.getByRole('heading', {level: 1})).toHaveText('आज की बड़ी खबरें');
  await expect(page.getByRole('heading', { level: 1 })).toHaveCSS('font-size', '30px');
  await expect(page.getByRole('heading', { name: news.title }).first()).toBeVisible();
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
  await page.locator('[data-custom-select]').getByRole('button', { name: 'State', exact: true }).click();
  await page.locator('[role="option"][data-option-value="' + id + '"]').click();
  await page.locator('[data-custom-select]').getByRole('button', { name: 'Division', exact: true }).click();
  await page.locator('[role="option"][data-option-value="' + divisionId + '"]').click();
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
  await page.route('**/api/v1/admin/analytics?days=*', route => route.fulfill({ json: { from: '2026-12-05', through: '2026-12-11', views: 42, viewedArticles: 1, publishedArticles: 1, aiSubmissions: 0, ingestionSuccesses: 0, ingestionFailures: 0, socialPublications: 0, daily: [{ day: '2026-12-11', views: 42 }], categories: [], districts: [], topArticles: [], adSenseConfigured: false, adSenseEnabled: false, adSenseRevenue: null } }));
  await page.route('**/api/v1/auth/me', route => route.fulfill({ json: session.user }));
  await page.route('**/api/v1/account/profile', route => route.fulfill({ json: { ...session.user, displayName: route.request().postDataJSON().displayName } }));
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.goto('/login');
  await page.getByLabel('Email address').fill('admin@example.test');
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Admin dashboard' })).toBeVisible();
  await expect(page.getByText('38', { exact: true })).toBeVisible();
  await expect(page.locator('article').filter({ hasText: 'Article views' }).getByText('42', { exact: true })).toBeVisible();
  await expect(page.getByRole('img', { name: 'Dashboard daily article views' })).toBeVisible();
  await expect(page.getByRole('complementary', { name: 'Editorial sidebar' })).toHaveCSS('background-color', 'rgb(255, 255, 255)');
  await page.getByRole('button', { name: 'Toggle sidebar' }).click();
  await expect(page.getByRole('button', { name: 'Toggle sidebar' })).toHaveAttribute('aria-expanded', 'false');
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Open navigation' }).click();
  await expect(page.getByRole('button', { name: 'Open navigation' })).toHaveAttribute('aria-expanded', 'true');
  await page.getByRole('link', { name: 'My profile' }).click();
  await expect(page.getByRole('heading', { name: 'My profile' })).toBeVisible();
  await expect(page.getByText('admin@example.test', { exact: true })).toBeVisible();
  await page.getByLabel('Display name').fill('Updated Admin');
  await expect(page.getByRole('button', { name: 'Save profile' })).toBeEnabled();
  await page.getByRole('button', { name: 'Save profile' }).click();
  await expect(page.getByRole('heading', { name: 'Updated Admin' })).toBeVisible();
  await expect(page.getByText('Profile updated.', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Dismiss notification' }).click();
  await expect(page.getByText('Profile updated.', { exact: true })).toHaveCount(0);
});

test('editor creates a Hindi draft with sources and reads revision history', async ({ page }) => {
  const id = '00000000-0000-4000-9000-000000000001';
  const categoryId = '00000000-0000-4000-7000-000000000001';
  const districtId = '00000000-0000-4000-3000-000000000001';
  const user = { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'staff@example.test', displayName: 'Staff', role: 'BackOfficeUser' };
  const now = new Date().toISOString();
  const session = { accessToken: 'test-staff-access', refreshToken: 'test-staff-refresh', accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(), user };
  await page.route('**/api/v1/auth/login', route => route.fulfill({ json: session }));
  await page.route('**/api/v1/editorial/overview', route => route.fulfill({ json: { states: 1, divisions: 9, districts: 38, categories: 14, activeStaff: null, inactiveStaff: null } }));
  await page.route('**/api/v1/masters/categories', route => route.fulfill({ json: [{ id: categoryId, name: 'Politics', nameHindi: 'राजनीति', slug: 'politics', isActive: true, sortOrder: 1 }] }));
  await page.route('**/api/v1/masters/regions/District', route => route.fulfill({ json: [{ id: districtId, parentId: null, name: 'Patna', nameHindi: 'पटना', slug: 'patna', isActive: true }] }));
  let saved: any = null;
  await page.route('**/api/v1/admin/news**', async route => {
    const req = route.request();
    const url = new URL(req.url());
    if (req.method() === 'POST') {
      const article = req.postDataJSON();
      expect(article.title).toBe('पटना समाचार परीक्षण');
      expect(article.sources).toHaveLength(1);
      expect(article.districtId).toBe(districtId);
      expect(article.tags).toEqual(['बिहार', 'स्थानीय']);
      expect(article.content).toContain('## शीर्षक');
      expect(article.version).toBe(0);
      saved = { id, authorId: user.id, status: 'Draft', origin: 'Manual', article: { ...article, version: 1 }, createdAt: now, updatedAt: now, publishedAt: null };
      return route.fulfill({ status: 201, json: saved });
    }
    if (url.pathname.endsWith('/revisions')) return route.fulfill({ json: [{ version: 1, editorId: user.id, createdAt: now, snapshotJson: JSON.stringify(saved.article) }] });
    if (url.pathname.endsWith(id)) return route.fulfill({ json: saved });
    const items = saved ? [{ id, title: saved.article.title, slug: saved.article.slug, status: 'Draft', origin: 'Manual', categoryId, districtId, isBreakingNews: false, isFeatured: false, updatedAt: now, version: 1 }] : [];
    return route.fulfill({ json: { items, total: items.length, page: 1, pageSize: 20 } });
  });
  await page.goto('/login');
  await page.getByLabel('Email address').fill(user.email);
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('navigation', { name: 'Editorial navigation' }).getByRole('link', { name: 'Create news' }).click();
  await expect(page.getByRole('heading', { name: 'Create news' })).toBeVisible();
  await page.getByLabel('Headline', { exact: true }).fill('पटना समाचार परीक्षण');
  await page.getByLabel('URL slug').fill('patna-test');
  await page.getByLabel('Summary', { exact: true }).fill('परीक्षण सारांश');
  await page.getByLabel('Article body').fill('परीक्षण समाचार का विवरण।');
  await page.getByRole('button', { name: 'Category', exact: true }).click();
  await page.locator('[role="option"][data-option-value="' + categoryId + '"]').click();
  await page.getByRole('button', { name: 'District', exact: true }).click();
  await page.locator('[role="option"][data-option-value="' + districtId + '"]').click();
  await page.getByRole('button', { name: 'Event date and time (IST)', exact: true }).click();
  await page.getByRole('button', { name: 'Today', exact: true }).click();
  await page.getByLabel('Hour (IST)', { exact: true }).fill('10');
  await page.getByLabel('Minute', { exact: true }).fill('30');
  await page.getByRole('button', { name: 'Apply', exact: true }).click();
  await expect(page.getByRole('button', { name: 'Event date and time (IST)', exact: true })).toContainText('10:30');
  await page.getByLabel('Tags (comma-separated)').fill('बिहार, स्थानीय');
  await page.getByRole('button', { name: 'Heading', exact: true }).click();
  await expect(page.getByLabel('Article body')).toHaveValue(/## शीर्षक/);
  await page.getByText('Article preview', { exact: true }).click();
  await expect(page.getByRole('heading', { name: 'शीर्षक', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Add source' }).click();
  await page.getByLabel('Source name').fill('Official source');
  await page.getByLabel('Source URL').fill('https://example.test/news');
  await page.getByRole('button', { name: 'Save draft' }).click();
  await expect(page).toHaveURL(new RegExp('/editorial/news/' + id + '$'));
  await expect(page.getByLabel('Headline', { exact: true })).toHaveValue('पटना समाचार परीक्षण');
  await page.getByRole('link', { name: 'Revision history' }).click();
  await expect(page.getByText(/Version 1 ·/)).toBeVisible();
  await page.getByRole('navigation', { name: 'Editorial navigation' }).getByRole('link', { name: 'News articles' }).click();
  await expect(page.getByText('पटना समाचार परीक्षण', { exact: true })).toBeVisible();
});

test('superadmin reviews and publishes only after approval', async ({ page }) => {
  const id = '00000000-0000-4000-9000-000000000009';
  const user = { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'admin@example.test', displayName: 'Admin', role: 'SuperAdmin' };
  const now = new Date().toISOString();
  const session = { accessToken: 'test-admin-access', refreshToken: 'test-admin-refresh', accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(), user };
  let status = 'PendingApproval', version = 2;
  const history: any[] = [];
  const fields = { title: 'पटना समीक्षा परीक्षण', slug: 'review-test', summary: 'सारांश', content: 'विवरण', categoryId: '00000000-0000-4000-7000-000000000001', districtId: null, seoTitle: '', seoDescription: '', socialCaption: '', isBreakingNews: false, isFeatured: false, eventAt: null, sources: [{ name: 'Official', url: 'https://example.test/news' }], tags: [], additionalDistrictIds: [], featuredMediaId: null };
  await page.route('**/api/v1/auth/login', route => route.fulfill({ json: session }));
  await page.route('**/api/v1/editorial/overview', route => route.fulfill({ json: { states: 1, divisions: 9, districts: 38, categories: 14, activeStaff: 1, inactiveStaff: 0 } }));
  await page.route('**/api/v1/admin/news**', async route => {
    const req = route.request(), url = new URL(req.url());
    if (req.method() === 'POST') {
      const action = url.pathname.split('/').at(-1);
      expect(req.postDataJSON().version).toBe(version);
      const from = status;
      if (action === 'approve') { expect(status).toBe('PendingApproval'); status = 'Approved'; }
      else if (action === 'publish') { expect(status).toBe('Approved'); status = 'Published'; }
      else throw new Error('Unexpected workflow action');
      version++;
      history.unshift({ fromStatus: from, toStatus: status, actorId: user.id, actorName: user.displayName, version, note: '', createdAt: now });
      return route.fulfill({ json: { articleId: id, status, version, updatedAt: now, publishedAt: status === 'Published' ? now : null } });
    }
    if (url.pathname.endsWith('/history')) return route.fulfill({ json: history });
    if (url.pathname.endsWith('/duplicates')) return route.fulfill({ json: [] });
    if (url.pathname.endsWith(id)) return route.fulfill({ json: { id, authorId: user.id, status, origin: 'Manual', article: { ...fields, version }, createdAt: now, updatedAt: now, publishedAt: status === 'Published' ? now : null } });
    const items = url.searchParams.get('status') === status ? [{ id, title: fields.title, slug: fields.slug, status, origin: 'Manual', categoryId: fields.categoryId, districtId: null, isBreakingNews: false, isFeatured: false, updatedAt: now, version }] : [];
    return route.fulfill({ json: { items, total: items.length, page: 1, pageSize: 20 } });
  });
  await page.goto('/login');
  await page.getByLabel('Email address').fill(user.email);
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('link', { name: 'Approval queue' }).click();
  await page.getByRole('link', { name: 'Open review' }).click();
  await expect(page.getByRole('heading', { name: fields.title })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Publish', exact: true })).toHaveCount(0);
  await page.getByRole('button', { name: 'Approve', exact: true }).click();
  await page.getByRole('button', { name: 'Confirm Approve' }).click();
  await expect(page.getByRole('button', { name: 'Publish', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Publish', exact: true }).click();
  await page.getByRole('button', { name: 'Confirm Publish' }).click();
  await expect(page.getByText('Approved → Published', { exact: true })).toBeVisible();
});

test('superadmin saves sponsor placement and public homepage renders only active ads', async ({ page }) => {
  const user = { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'admin@example.test', displayName: 'Admin', role: 'SuperAdmin' };
  const session = { accessToken: 'test-admin-access', refreshToken: 'test-admin-refresh', accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(), user };
  const news = { slug: 'ad-test-news', title: 'बिहार समाचार', summary: 'सारांश', category: 'राजनीति', categorySlug: 'politics', district: null, districtSlug: null, featuredMediaId: null, imageAlt: null, publishedAt: new Date().toISOString(), isBreakingNews: false, isFeatured: true };
  const row = { key: 'home-top', label: 'Homepage top', mode: 'House', enabled: false, title: '', description: '', destinationUrl: '', adUnitId: '', startsAt: null, endsAt: null, updatedAt: null, version: 0 };
  let saved = row;
  let googleRequests = 0;
  await page.route('https://pagead2.googlesyndication.com/**', route => { googleRequests++; return route.abort(); });
  await page.route('**/api/v1/auth/login', route => route.fulfill({ json: session }));
  await page.route('**/api/v1/admin/advertisements/settings', route => route.fulfill({ json: { adSenseConfigured: true, adSenseEnabled: true, publisherId: 'pub-1234567890123456' } }));
  await page.route('**/api/v1/admin/advertisements/placements', route => route.fulfill({ json: [saved] }));
  await page.route('**/api/v1/admin/advertisements/placements/home-top', route => {
    expect(route.request().method()).toBe('PUT');
    const value = route.request().postDataJSON();
    expect(value.version).toBe(0);
    expect(value.enabled).toBe(true);
    saved = { ...saved, ...value, version: 1, updatedAt: new Date().toISOString() };
    return route.fulfill({ json: saved });
  });
  await page.route('**/api/v1/masters/**', route => route.fulfill({ json: [] }));
  await page.route('**/api/v1/homepage', route => route.fulfill({ json: { featured: [news], breaking: [], latest: [news] } }));
  await page.route('**/api/v1/advertisements/active', route => route.fulfill({
    json: [
      ...(saved.enabled ? [{ key: saved.key, mode: saved.mode, title: saved.title, description: saved.description, destinationUrl: saved.destinationUrl, adClient: null, adUnitId: null }] : []),
      { key: 'home-between-sections', mode: 'AdSense', title: '', description: '', destinationUrl: '', adClient: 'ca-pub-1234567890123456', adUnitId: '1234567890' }
    ]
  }));
  await page.goto('/login');
  await page.getByLabel('Email address').fill(user.email);
  await page.getByLabel('Password', { exact: true }).fill('test-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('link', { name: 'Advertisements', exact: true }).click();
  await page.getByRole('button', { name: 'Edit placement' }).click();
  await expect(page.getByRole('dialog', { name: 'Edit advertisement' })).toBeVisible();
  await page.getByLabel('Enable placement').check();
  await page.getByLabel('Sponsor title').fill('Local sponsor');
  await page.getByLabel('Description', { exact: true }).fill('Sponsored details');
  await page.getByLabel('HTTPS destination').fill('https://example.test/sponsor');
  await page.getByRole('button', { name: 'Save placement' }).click();
  await expect(page.getByText('Local sponsor', { exact: true })).toBeVisible();
  await page.goto('/');
  const sponsor = page.getByRole('link', { name: 'Local sponsor' });
  await expect(sponsor).toHaveAttribute('href', 'https://example.test/sponsor', { timeout: 15_000 });
  await expect(sponsor).toHaveAttribute('rel', 'sponsored noopener noreferrer');
  await expect(page.getByText('प्रायोजित विज्ञापन', { exact: true })).toBeVisible();
  // A second configured placement must not send an ad request without a CMP.
  await expect(page.locator('script[src*="adsbygoogle.js"]')).toHaveCount(0);
  expect(googleRequests).toBe(0);
});


test('custom public district selector supports search and keyboard dismissal', async ({ page }) => {
  const district = { id: '00000000-0000-4000-3000-000000000001', parentId: null, name: 'Patna', nameHindi: 'पटना', slug: 'patna', isActive: true };
  await page.route('**/api/v1/masters/**', route => route.fulfill({ json: route.request().url().endsWith('/District') ? [district] : [] }));
  await page.route('**/api/v1/site/settings', route => route.fulfill({ json: { profile: { brandName: 'खबरवा', tagline: 'अपनी मिट्टी, अपनी खबर।', publisherName: '', contactEmail: '', grievanceEmail: '', grievanceOfficer: '', officeAddress: '', facebookUrl: '', instagramUrl: '', version: 0 }, publishedPolicyKeys: [] } }));
  await page.route('**/api/v1/homepage', route => route.fulfill({ json: { featured: [], breaking: [], latest: [] } }));
  await page.route('**/api/v1/news/district/patna**', route => route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 20 } }));
  await page.goto('/');
  const selector = page.getByRole('button', { name: 'जिला चुनें', exact: true });
  const before = await page.locator('#main-content').boundingBox();
  await selector.click();
  const search = page.getByRole('searchbox', { name: 'Search जिला चुनें' });
  await expect(search).toBeVisible();
  const after = await page.locator('#main-content').boundingBox();
  expect(Math.abs(after!.y - before!.y)).toBeLessThan(2);
  await search.fill('पटना');
  await expect(page.getByRole('option', { name: 'पटना', exact: true })).toBeVisible();
  await search.press('Escape');
  await expect(search).toHaveCount(0);
  await selector.click();
  await search.fill('Patna');
  await expect(page.getByRole('option', { name: 'पटना', exact: true })).toBeVisible();
  await search.press('ArrowDown');
  await page.getByRole('option', { name: 'पटना', exact: true }).press('Enter');
  await expect(page).toHaveURL(/\/district\/patna$/);
});


test('public mobile navigation fits the viewport and routes to latest news', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.route('**/api/v1/masters/**', r => r.fulfill({ json: [] }));
  await page.route('**/api/v1/site/settings', r => r.fulfill({ json: { profile: { brandName: 'खबरवा', tagline: 'अपनी मिट्टी, अपनी खबर।', publisherName: '', contactEmail: '', grievanceEmail: '', grievanceOfficer: '', officeAddress: '', facebookUrl: '', instagramUrl: '', version: 0 }, publishedPolicyKeys: [] } }));
  await page.route('**/api/v1/homepage', r => r.fulfill({ json: { featured: [], breaking: [], latest: [] } }));
  await page.route('**/api/v1/news/latest**', r => r.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 20 } }));
  await page.goto('/');
  const nav = page.getByRole('navigation', { name: 'मोबाइल नेविगेशन' });
  await expect(nav).toBeVisible();
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
  await nav.getByRole('link', { name: 'ताज़ा', exact: true }).click();
  await expect(page).toHaveURL(/\/latest$/);
  await expect(nav.getByRole('link', { name: 'ताज़ा', exact: true })).toHaveClass(/active/);
});


test('article reader switches language, scales text and displays published corrections', async ({ page }) => {
  const now = new Date().toISOString();
  const news = { slug: 'reading-test', title: 'हिंदी शीर्षक', summary: 'हिंदी सारांश', category: 'राजनीति', categorySlug: 'politics', district: null, districtSlug: null, featuredMediaId: null, imageAlt: null, publishedAt: now, isBreakingNews: false, isFeatured: false };
  await page.route('**/api/v1/masters/**', r => r.fulfill({ json: [] }));
  await page.route('**/api/v1/site/settings', r => r.fulfill({ json: { profile: { brandName: 'खबरवा', tagline: 'अपनी मिट्टी, अपनी खबर।', publisherName: '', contactEmail: '', grievanceEmail: '', grievanceOfficer: '', officeAddress: '', facebookUrl: '', instagramUrl: '', version: 0 }, publishedPolicyKeys: [] } }));
  await page.route('**/api/v1/advertisements/active', r => r.fulfill({ json: [] }));
  await page.route('**/api/v1/news/reading-test/view', r => r.fulfill({ status: 204 }));
  await page.route('**/api/v1/news/reading-test', r => r.fulfill({ json: { news, content: 'मूल समाचार का विवरण।', seoTitle: '', seoDescription: '', eventAt: null, updatedAt: now, imageCredit: null, tags: [], sources: [], related: [], corrections: [{ notice: 'प्रकाशित सुधार सूचना।', createdAt: now }], english: { title: 'English headline', summary: 'English summary', content: 'English article body.' } } }));
  await page.goto('/news/reading-test');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(news.title);
  await expect(page.getByText('प्रकाशित सुधार सूचना।', { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'English', exact: true }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('English headline');
  await expect(page.locator('.kw-article-body')).toHaveAttribute('lang', 'en');
  await page.getByRole('button', { name: 'Increase text size' }).click();
  await expect(page.locator('.kw-reading-content')).toHaveClass(/kw-reading-size-2/);
  await expect(page.getByRole('button', { name: 'Increase text size' })).toBeDisabled();
  await page.getByRole('button', { name: 'Reset text size' }).click();
  await expect(page.locator('.kw-reading-content')).toHaveClass(/kw-reading-size-1/);
  await expect(page.getByRole('progressbar', { name: 'Reading progress' })).toBeAttached();
});


test('authentication layout supports mobile password visibility and recovery navigation', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/login');
  await expect(page.getByRole('heading', { name: 'Editorial sign in' })).toBeVisible();
  const password = page.getByLabel('Password', { exact: true });
  await password.fill('example-password');
  await page.getByRole('button', { name: 'Show password', exact: true }).click();
  await expect(password).toHaveAttribute('type', 'text');
  await page.getByRole('button', { name: 'Hide password', exact: true }).click();
  await expect(password).toHaveAttribute('type', 'password');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
  await page.getByRole('link', { name: 'Forgot password?' }).click();
  await expect(page).toHaveURL(/\/forgot-password$/);
  await expect(page.getByRole('heading', { name: 'Forgot password' })).toBeVisible();
  await page.getByRole('link', { name: 'Back to sign in' }).click();
  await expect(page).toHaveURL(/\/login$/);
});


test('media library shows authenticated thumbnails, crop presets and protected deletion', async ({ page }) => {
  const user = { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'admin@example.test', displayName: 'Admin', role: 'SuperAdmin' };
  const session = { accessToken: 'test-admin-access', refreshToken: 'test-admin-refresh', accessTokenExpiresAt: new Date(Date.now() + 900000).toISOString(), user };
  const id = '00000000-0000-4000-9000-000000000010';
  const image = { id, originalName: 'bihar.webp', altText: 'Bihar newsroom', credit: 'Staff', rightsNote: 'Own image', contentType: 'image/webp', width: 1600, height: 900, sizeBytes: 2048, createdAt: new Date().toISOString(), isReferenced: true };
  await page.route('**/api/v1/auth/login', r => r.fulfill({ json: session }));
  await page.route('**/api/v1/editorial/overview', r => r.fulfill({ json: { states: 1, divisions: 9, districts: 38, categories: 14, activeStaff: 1, inactiveStaff: 0 } }));
  await page.route('**/api/v1/admin/analytics?days=*', r => r.fulfill({ json: { from: '2026-12-05', through: '2026-12-11', views: 0, viewedArticles: 0, publishedArticles: 0, aiSubmissions: 0, ingestionSuccesses: 0, ingestionFailures: 0, socialPublications: 0, daily: [], categories: [], districts: [], topArticles: [], adSenseConfigured: false, adSenseEnabled: false, adSenseRevenue: null } }));
  await page.route('**/api/v1/editorial/media?*', r => r.fulfill({ json: { items: [image], total: 1, page: 1, pageSize: 20 } }));
  const pixel = Buffer.from('UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEAAUAmJaQAA3AA/v89WAAAAA==', 'base64');
  let thumbnails = 0;
  await page.route('**/api/v1/editorial/media/' + id + '/thumbnail', r => { expect(r.request().headers().authorization).toBe('Bearer test-admin-access'); thumbnails++; return r.fulfill({ contentType: 'image/webp', body: pixel }); });
  await page.route('**/api/v1/editorial/media/' + id + '/content', r => r.fulfill({ contentType: 'image/webp', body: pixel }));
  await page.goto('/login'); await page.getByLabel('Email address').fill(user.email); await page.getByLabel('Password', { exact: true }).fill('test-password'); await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('navigation', { name: 'Editorial navigation' }).getByRole('link', { name: 'Media library' }).click();
  await expect(page.getByText('bihar.webp', { exact: true })).toBeVisible();
  await expect(page.locator('.kw-media-card img')).toHaveAttribute('src', /^data:image\/webp;base64,/);
  expect(thumbnails).toBe(1);
  await expect(page.getByRole('button', { name: 'Delete unused' })).toBeDisabled();
  await page.getByRole('button', { name: 'Crop copy' }).click();
  const dialog = page.getByRole('dialog', { name: 'Crop image copy' });
  await dialog.getByRole('button', { name: '1:1', exact: true }).click();
  await expect(dialog.getByLabel('Width (px)')).toHaveValue('900');
  await expect(dialog.getByLabel('Height (px)')).toHaveValue('900');
  await dialog.getByRole('button', { name: 'Close dialog' }).click();
  await page.getByRole('button', { name: 'Upload image', exact: true }).click();
  await expect(page.getByRole('dialog', { name: 'Upload image' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Upload', exact: true })).toBeDisabled();
});


function themeToggle(page: import('@playwright/test').Page, hindi = false) {
  return page.getByRole('button', {
    name: hindi ? /डार्क मोड चालू करें|लाइट मोड चालू करें/ : /Switch to (dark|light) mode/
  });
}

async function setThemeViaToggle(page: import('@playwright/test').Page, target: 'light' | 'dark', hindi = false) {
  const toggle = themeToggle(page, hindi);
  await expect(toggle).toBeEnabled();
  const pressed = await toggle.getAttribute('aria-pressed');
  if ((target === 'dark') !== (pressed === 'true')) {
    await toggle.click();
  }
  await expect(toggle).toHaveAttribute('aria-pressed', target === 'dark' ? 'true' : 'false');
  await expect(toggle).toHaveAccessibleName(
    hindi
      ? (target === 'dark' ? 'लाइट मोड चालू करें' : 'डार्क मोड चालू करें')
      : (target === 'dark' ? 'Switch to light mode' : 'Switch to dark mode')
  );
  await expect(page.locator('html')).toHaveAttribute('data-theme', target);
}

function isDistrictBoundariesUrl(rawUrl: string) {
  return new URL(rawUrl).pathname.endsWith('/geo/bihar-districts.json');
}

async function stubPublicHome(page: import('@playwright/test').Page, newsItem?: Record<string, unknown>) {
  await page.route('**/api/v1/masters/**', route => route.fulfill({ json: [] }));
  await page.route('**/api/v1/site/settings', route => route.fulfill({
    json: {
      profile: {
        brandName: 'खबरवा',
        tagline: 'अपनी मिट्टी, अपनी खबर।',
        publisherName: '',
        contactEmail: '',
        grievanceEmail: '',
        grievanceOfficer: '',
        officeAddress: '',
        facebookUrl: '',
        instagramUrl: '',
        version: 0
      },
      publishedPolicyKeys: []
    }
  }));
  await page.route('**/api/v1/homepage', route => route.fulfill({
    json: { featured: newsItem ? [newsItem] : [], breaking: [], latest: newsItem ? [newsItem] : [] }
  }));
  await page.route('**/api/v1/advertisements/active', route => route.fulfill({ json: [] }));
}

test('theme preference persists across public, login and system changes', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', error => errors.push(error.message));
  await stubPublicHome(page);
  await page.emulateMedia({ colorScheme: 'light' });
  await page.goto('/login');
  const root = page.locator('html');
  const picker = themeToggle(page, false);
  await expect(picker).toBeEnabled();
  await expect(picker).toHaveAccessibleName('Switch to dark mode');
  await expect(picker).toHaveAttribute('aria-pressed', 'false');
  await expect(root).toHaveAttribute('data-theme', 'light');
  await picker.focus();
  await page.keyboard.press('Enter');
  await expect(root).toHaveAttribute('data-theme', 'dark');
  await expect(picker).toHaveAccessibleName('Switch to light mode');
  await expect(picker).toHaveAttribute('aria-pressed', 'true');
  await expect(page.locator('.kw-auth-main')).toHaveCSS('background-color', 'rgb(11, 18, 32)');
  expect(await page.evaluate(() => localStorage.getItem('khabarwa.theme'))).toBe('dark');
  await page.reload({ waitUntil: 'domcontentloaded' });
  expect(await page.evaluate(() => document.documentElement.dataset.theme)).toBe('dark');
  await expect(picker).toBeEnabled();
  await expect(picker).toHaveAccessibleName('Switch to light mode');
  await expect(picker).toHaveAttribute('aria-pressed', 'true');
  await page.getByRole('link', { name: 'Back to news' }).click();
  const publicPicker = themeToggle(page, true);
  await expect(publicPicker).toBeEnabled();
  await expect(publicPicker).toHaveAccessibleName('लाइट मोड चालू करें');
  await expect(publicPicker).toHaveAttribute('aria-pressed', 'true');
  await expect(root).toHaveAttribute('data-theme', 'dark');
  await publicPicker.focus();
  await page.keyboard.press('Space');
  await expect(root).toHaveAttribute('data-theme', 'light');
  await expect(publicPicker).toHaveAccessibleName('डार्क मोड चालू करें');
  await expect(publicPicker).toHaveAttribute('aria-pressed', 'false');
  expect(await page.evaluate(() => localStorage.getItem('khabarwa.theme'))).toBe('light');
  await page.evaluate(() => (window as Window & { khabarwaTheme?: { set: (value: string) => string } }).khabarwaTheme?.set('system'));
  await expect(root).toHaveAttribute('data-theme', 'light');
  await expect(publicPicker).toHaveAttribute('aria-pressed', 'false');
  await page.emulateMedia({ colorScheme: 'dark' });
  await expect(root).toHaveAttribute('data-theme', 'dark');
  await expect(publicPicker).toHaveAccessibleName('लाइट मोड चालू करें');
  await expect(publicPicker).toHaveAttribute('aria-pressed', 'true');
  await publicPicker.click();
  await expect(root).toHaveAttribute('data-theme', 'light');
  expect(await page.evaluate(() => localStorage.getItem('khabarwa.theme'))).toBe('light');
  expect(errors).toEqual([]);
});


for (const viewport of [{ width: 360, height: 800 }, { width: 768, height: 1024 }, { width: 1440, height: 900 }]) {
  test(`public responsive audit at ${viewport.width}px in light and dark themes`, async ({ page }, info) => {
    test.setTimeout(60000);
    const errors: string[] = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize(viewport);
    const news = { slug: 'audit-news', title: 'बिहार की स्थानीय खबरों का परीक्षण', summary: 'समाचार सारांश', category: 'राजनीति', categorySlug: 'politics', district: 'पटना', districtSlug: 'patna', featuredMediaId: null, imageAlt: null, publishedAt: new Date().toISOString(), isBreakingNews: false, isFeatured: true };
    await page.route('**/api/v1/masters/**', r => r.fulfill({ json: [] }));
    await page.route('**/api/v1/site/settings', r => r.fulfill({ json: { profile: { brandName: 'खबरवा', tagline: 'अपनी मिट्टी, अपनी खबर।', publisherName: '', contactEmail: '', grievanceEmail: '', grievanceOfficer: '', officeAddress: '', facebookUrl: '', instagramUrl: '', version: 0 }, publishedPolicyKeys: [] } }));
    await page.route('**/api/v1/homepage', r => r.fulfill({ json: { featured: [news], breaking: [], latest: [news] } }));
    await page.route('**/api/v1/news/latest**', r => r.fulfill({ json: { items: [news], total: 1, page: 1, pageSize: 20 } }));
    await page.route('**/api/v1/advertisements/active', r => r.fulfill({ json: [] }));
    for (const theme of ['light', 'dark'] as const) {
      await page.goto('/latest');
      await setThemeViaToggle(page, theme, true);
      await expect(page.getByRole('heading', { name: news.title, exact: true })).toBeVisible();
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
      const card = page.locator('main article').first();
      await expect(card).toHaveCSS('background-color', theme === 'dark' ? 'rgb(33, 27, 30)' : 'rgb(255, 255, 255)');
      await page.screenshot({ path: info.outputPath(`feed-${viewport.width}-${theme}.png`), fullPage: true, animations: 'disabled' });
      await page.goto('/local-news'); await expect(page.getByRole('heading', { name: 'अपने इलाके की खबरें' })).toBeVisible();
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
      await expect(page.locator('html')).toHaveAttribute('data-theme', theme);
      await page.screenshot({ path: info.outputPath(`local-${viewport.width}-${theme}.png`), fullPage: true, animations: 'disabled' });
    }
    expect(errors).toEqual([]);
  });
}


// Read-only fixtures: no real credentials or provider requests are sent.
for (const viewport of [{ width: 360, height: 800 }, { width: 768, height: 1024 }, { width: 1440, height: 900 }]) {
  test(`admin layout audit at ${viewport.width}px in both themes`, async ({ page }, info) => {
    test.setTimeout(180000);
    await page.setViewportSize(viewport);
    const user = { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'admin@example.test', displayName: 'Audit Admin', role: 'SuperAdmin' };
    const session = { accessToken: 'audit-access', refreshToken: 'audit-refresh', accessTokenExpiresAt: new Date(Date.now() + 3600000).toISOString(), user };
    const id = '00000000-0000-4000-9000-000000000010', now = new Date().toISOString();
    const profile = { brandName: 'खबरवा', tagline: 'अपनी मिट्टी, अपनी खबर।', publisherName: 'Audit publisher', contactEmail: 'contact@example.test', grievanceEmail: '', grievanceOfficer: '', officeAddress: '', facebookUrl: '', instagramUrl: '', version: 1 };
    const category = { id, name: 'Politics', nameHindi: 'राजनीति', slug: 'politics', isActive: true, sortOrder: 1 };
    const paged = (items: any[]) => ({ items, total: items.length, page: 1, pageSize: 20 });
    const account = { id, platform: 'Facebook', externalId: '123456789012345', name: 'Audit Facebook page', isActive: true, createdAt: now };
    const placement = { key: 'home-top', label: 'Homepage top', mode: 'House', enabled: false, title: 'Audit sponsor', description: 'Sponsor description', destinationUrl: 'https://example.test/sponsor', adUnitId: '', startsAt: null, endsAt: null, updatedAt: null, version: 1 };
    const fixtures: [string, any][] = [
      ['**/api/v1/auth/login', session], ['**/api/v1/auth/refresh', session], ['**/api/v1/auth/me', user],
      ['**/api/v1/editorial/overview', { states: 1, divisions: 9, districts: 38, categories: 14, activeStaff: 1, inactiveStaff: 0 }],
      ['**/api/v1/admin/analytics?days=*', { from: '2026-12-05', through: '2026-12-11', views: 42, viewedArticles: 1, publishedArticles: 1, aiSubmissions: 0, ingestionSuccesses: 0, ingestionFailures: 0, socialPublications: 0, daily: [{ day: '2026-12-11', views: 42 }], categories: [], districts: [], topArticles: [], adSenseConfigured: false, adSenseEnabled: false, adSenseRevenue: null }],
      ['**/api/v1/masters/**', []], ['**/api/v1/admin/news?*', paged([])], ['**/api/v1/admin/users?*', paged([{ ...user, role: 'BackOfficeUser', isActive: true }])],
      ['**/api/v1/admin/masters/categories', [category]], ['**/api/v1/admin/masters/regions/**', [{ id, parentId: null, name: 'Bihar', nameHindi: 'बिहार', slug: 'bihar', isActive: true }]],
      ['**/api/v1/editorial/media?*', paged([])], ['**/api/v1/admin/social/accounts', [account]], ['**/api/v1/admin/social/posts?*', paged([])],
      ['**/api/v1/admin/advertisements/settings', { adSenseConfigured: false, adSenseEnabled: false, publisherId: null }], ['**/api/v1/admin/advertisements/placements', [placement]],
      ['**/api/v1/admin/integration/overview', { activeKeys: 0, ingestedArticles: 0, pendingApproval: 0, published: 0, accepted24Hours: 0, rejected24Hours: 0 }], ['**/api/v1/admin/integration/keys', []], ['**/api/v1/admin/integration/logs?*', paged([])],
      ['**/api/v1/admin/settings/profile', profile], ['**/api/v1/admin/settings/policies', [{ key: 'privacy-policy', title: 'Privacy policy', body: 'Audit fixture', isPublished: false, version: 1, updatedAt: now }]]
    ];
    for (const [pattern, json] of fixtures) await page.route(pattern, r => r.fulfill({ json }));
    await page.goto('/login'); await page.getByLabel('Email address').fill(user.email); await page.getByLabel('Password', { exact: true }).fill('test-password'); await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByRole('heading', { name: 'Admin dashboard', exact: true })).toBeVisible();
    const routes = [
      ['/admin/dashboard', 'Admin dashboard', 'Article views'], ['/editorial/news', 'News articles', 'No news articles found.'], ['/admin/news-approval', 'Approval queue', 'No articles in this stage.'], ['/editorial/media', 'Media library', 'No images found'], ['/admin/users', 'Staff users', 'Audit Admin'], ['/admin/regions', 'Regions', 'Bihar'], ['/admin/categories', 'News categories', 'Politics'], ['/admin/social/accounts', 'Social accounts', 'Audit Facebook page'], ['/admin/social/posts', 'Social publishing', 'No social posts prepared.'], ['/admin/advertisements', 'Advertisements', 'Homepage top'], ['/admin/analytics', 'Analytics & reports', 'Daily article views'], ['/admin/integration', 'News integration', 'No integration keys issued.'], ['/admin/settings', 'Website settings', 'Brand preview'], ['/account/profile', 'My profile', 'Personal information']
    ];
    for (const theme of ['light', 'dark'] as const) {
      await setThemeViaToggle(page, theme, false);
      for (const [path, heading, marker] of routes) {
        await page.goto(path); const main = page.locator('#editorial-content');
        await expect(main.getByRole('heading', { name: heading, exact: true })).toBeVisible({ timeout: 15_000 });
        await expect(main.getByText(marker, { exact: true }).first()).toBeVisible();
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme);
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
        expect(await main.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true);
        await page.screenshot({ path: info.outputPath(`admin-${viewport.width}-${theme}-${path.replaceAll('/', '-')}.png`), animations: 'disabled' });
      }
      await page.goto('/admin/categories'); await page.getByRole('button', { name: 'Add category' }).click();
      const drawer = page.getByRole('dialog', { name: 'Add category' }); await expect(drawer).toBeVisible(); await expect(drawer.getByRole('button', { name: 'Save', exact: true })).toBeVisible();
      // The drawer slides into view; assert its final bounds, not an intermediate frame.
      await expect.poll(() => drawer.evaluate(el => { const r = el.getBoundingClientRect(); return r.left >= -1 && r.right <= innerWidth + 1 && r.bottom <= innerHeight + 1; })).toBe(true);
      await page.screenshot({ path: info.outputPath(`category-drawer-${viewport.width}-${theme}.png`), animations: 'disabled' });
      await drawer.getByRole('button', { name: 'Close dialog' }).click(); await expect(drawer).not.toBeVisible();
    }
  });
}


test('public grievance submission and private reference tracking', async ({ page }) => {
  const ref = 'khb_' + 'A'.repeat(64), now = new Date().toISOString();
  await page.route('**/api/v1/masters/**', r => r.fulfill({ json: [] }));
  await page.route('**/api/v1/grievances/availability', r => r.fulfill({ json: { enabled: true } }));
  await page.route('**/api/v1/grievances', r => { expect(r.request().postDataJSON().articleSlug).toBe('audit-news'); return r.fulfill({ status: 201, json: { reference: ref, status: 'Submitted', createdAt: now } }) });
  await page.route('**/api/v1/grievances/track', r => { expect(r.request().postDataJSON().reference).toBe(ref); return r.fulfill({ json: { status: 'InReview', createdAt: now, updatedAt: now } }) });
  await page.goto('/grievances?article=audit-news'); await expect(page.getByLabel('ईमेल', { exact: true })).toBeVisible(); await page.getByLabel('ईमेल', { exact: true }).fill('reader@example.test'); await page.getByLabel('विवरण', { exact: true }).fill('This is a correction request for the published story.'); await page.getByRole('checkbox').check(); await page.getByRole('button', { name: 'शिकायत भेजें' }).click(); await expect(page.getByLabel('Complaint reference')).toHaveValue(ref); await page.getByRole('button', { name: 'स्थिति देखें', exact: true }).last().click(); await page.getByRole('button', { name: 'स्थिति देखें', exact: true }).last().click(); await expect(page.getByText('InReview', { exact: true })).toBeVisible(); expect(page.url()).not.toContain(ref);
});

test('approved branding loads in public light/dark themes, footer, and login', async ({ page, request }) => {
  const errors: string[] = [];
  page.on('pageerror', error => errors.push(error.message));
  await stubPublicHome(page);
  await page.setViewportSize({ width: 375, height: 812 });
  await page.goto('/');
  const header = page.locator('.kw-public-brand');
  await setThemeViaToggle(page, 'light', true);
  const light = header.locator('img.kw-brand-logo__light');
  await expect(light).toBeVisible();
  await expect.poll(() => light.evaluate((image: HTMLImageElement) => image.naturalWidth)).toBeGreaterThan(0);
  expect((await light.boundingBox())?.width).toBeLessThan(240);
  await expect(header.locator('img.kw-brand-logo__dark')).toBeHidden();
  await expect(page.locator('footer img.kw-brand-logo__dark')).toBeVisible();
  await setThemeViaToggle(page, 'dark', true);
  const dark = header.locator('img.kw-brand-logo__dark');
  await expect(light).toBeHidden();
  await expect(dark).toBeVisible();
  await expect.poll(() => dark.evaluate((image: HTMLImageElement) => image.naturalWidth)).toBeGreaterThan(0);
  await expect(page.locator('footer img.kw-brand-logo__dark')).toBeVisible();
  await expect(page.locator('link[rel="icon"][type="image/svg+xml"]')).toHaveAttribute('href', 'brand/favicon.svg');
  for (const [path, type] of [['favicon.svg', 'image/svg+xml'], ['header.webp', 'image/webp']]) {
    const response = await request.get('/brand/' + path);
    expect(response.ok()).toBeTruthy();
    expect(response.headers()['content-type']).toContain(type);
  }
  await page.goto('/login');
  const loginDark = page.locator('.kw-auth-mobile-brand img.kw-brand-logo__dark');
  await expect(loginDark).toBeVisible();
  await expect.poll(() => loginDark.evaluate((image: HTMLImageElement) => image.naturalWidth)).toBeGreaterThan(0);
  await expect(themeToggle(page, false)).toHaveAccessibleName('Switch to light mode');
  expect(errors).toEqual([]);
});

async function stubLocalDistrictFeeds(page: import('@playwright/test').Page) {
  const districts = [
    { id: '00000000-0000-4000-3000-000000000001', parentId: null, name: 'Patna', nameHindi: 'पटना', slug: 'patna', isActive: true },
    { id: '00000000-0000-4000-3000-000000000007', parentId: null, name: 'Saran', nameHindi: 'सारण', slug: 'saran', isActive: true }
  ];
  await page.route('**/api/v1/masters/**', route => route.fulfill({ json: route.request().url().endsWith('/District') ? districts : [] }));
  await page.route('**/api/v1/homepage', route => route.fulfill({ json: { featured: [], breaking: [], latest: [] } }));
  await page.route('**/api/v1/news/district/**', route => route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 20 } }));
}

test('district geolocation selects automatically on the first mobile home visit', async ({ page, context }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await context.grantPermissions(['geolocation'], { origin: 'http://localhost:5101' });
  await context.setGeolocation({ latitude: 25.5941, longitude: 85.1376, accuracy: 30 });
  await stubLocalDistrictFeeds(page);
  let boundariesRequests = 0;
  page.on('request', request => {
    if (isDistrictBoundariesUrl(request.url())) boundariesRequests++;
  });
  const districtRequest = page.waitForRequest('**/api/v1/news/district/patna**');
  await page.goto('/');
  await expect(page).toHaveURL('/district/patna');
  await districtRequest;
  expect(boundariesRequests).toBe(1);
  await expect(page.getByRole('button', { name: 'मेरी लोकेशन से जिला चुनें' })).toHaveCount(0);
  const selector = page.getByRole('button', { name: 'जिला चुनें', exact: true });
  await expect(selector).toContainText('पटना');
  expect(await page.evaluate(() => localStorage.getItem('khabarwa.local-district'))).toBe('patna');

  await context.clearPermissions();
  await page.goto('/');
  await expect(page).toHaveURL('/district/patna');
  expect(boundariesRequests).toBe(1);
  await selector.click();
  await page.locator('[role="option"][data-option-value="saran"]').click();
  await expect(page).toHaveURL('/district/saran');
  await page.goto('/');
  await expect(page).toHaveURL('/district/saran');
  await page.getByRole('button', { name: 'बिहार की सभी खबरें' }).click();
  await expect(page).toHaveURL('/');
  await context.grantPermissions(['geolocation'], { origin: 'http://localhost:5101' });
  await page.reload();
  await expect(selector).toBeEnabled();
  await expect(page).toHaveURL('/');
  expect(await page.evaluate(() => localStorage.getItem('khabarwa.local-district'))).toBe('__statewide__');
  expect(boundariesRequests).toBe(1);
});

test('district geolocation denial stays quiet and does not prompt again in the same tab', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, 'permissions', { value: { query: async () => ({ state: 'prompt' }) } });
    Object.defineProperty(navigator, 'geolocation', {
      value: {
        getCurrentPosition(_: unknown, reject: (error: { code: number }) => void) {
          const n = Number(sessionStorage.getItem('test-location-calls') || '0');
          sessionStorage.setItem('test-location-calls', String(n + 1));
          reject({ code: 1 });
        }
      }
    });
  });
  await stubLocalDistrictFeeds(page);
  await page.goto('/');
  await expect.poll(() => page.evaluate(() => sessionStorage.getItem('test-location-calls'))).toBe('1');
  await page.reload();
  const selector = page.getByRole('button', { name: 'जिला चुनें', exact: true });
  await expect(selector).toBeEnabled();
  await expect(page).toHaveURL('/');
  await expect(page.getByText('लोकेशन की अनुमति नहीं मिली', { exact: false })).toHaveCount(0);
  await selector.click();
  await page.locator('[role="option"][data-option-value="saran"]').click();
  await expect(page).toHaveURL('/district/saran');
  expect(await page.evaluate(() => sessionStorage.getItem('test-location-calls'))).toBe('1');
});

for (const position of [
  { name: 'outside Bihar', latitude: 28.6139, longitude: 77.209, accuracy: 30 },
  { name: 'low accuracy', latitude: 25.5941, longitude: 85.1376, accuracy: 14000 },
  { name: 'close to boundary', latitude: 25.24963, longitude: 84.87453, accuracy: 25 }
]) {
  test(`district geolocation does not guess when ${position.name}`, async ({ page, context }) => {
    await context.grantPermissions(['geolocation'], { origin: 'http://localhost:5101' });
    const { name, ...coordinates } = position;
    await context.setGeolocation(coordinates);
    await stubLocalDistrictFeeds(page);
    const response = page.waitForResponse(r => isDistrictBoundariesUrl(r.url()));
    await page.goto('/');
    expect((await response).ok()).toBeTruthy();
    const selector = page.getByRole('button', { name: 'जिला चुनें', exact: true });
    await expect(selector).toContainText('जिला चुनें');
    await expect(page).toHaveURL('/');
    expect(await page.evaluate(() => localStorage.getItem('khabarwa.local-district'))).toBeNull();
  });
}

test('manual district choice wins over a pending automatic location lookup', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, 'geolocation', {
      value: {
        getCurrentPosition(resolve: PositionCallback) {
          (window as Window & { finishDistrictLookup?: () => void }).finishDistrictLookup = () =>
            resolve({ coords: { latitude: 25.5941, longitude: 85.1376, accuracy: 30 } } as GeolocationPosition);
        }
      }
    });
  });
  await stubLocalDistrictFeeds(page);
  await page.goto('/');
  await page.waitForFunction(() => typeof (window as Window & { finishDistrictLookup?: () => void }).finishDistrictLookup === 'function');
  await page.getByRole('button', { name: 'जिला चुनें', exact: true }).click();
  await page.locator('[role="option"][data-option-value="saran"]').click();
  await expect(page).toHaveURL('/district/saran');
  const response = page.waitForResponse(r => isDistrictBoundariesUrl(r.url()));
  await page.evaluate(() => (window as Window & { finishDistrictLookup?: () => void }).finishDistrictLookup?.());
  expect((await response).ok()).toBeTruthy();
  await expect(page).toHaveURL('/district/saran');
  expect(await page.evaluate(() => localStorage.getItem('khabarwa.local-district'))).toBe('saran');
});

test('district geolocation does not run on a shared district link', async ({ page, context }) => {
  await context.grantPermissions(['geolocation'], { origin: 'http://localhost:5101' });
  await context.setGeolocation({ latitude: 25.5941, longitude: 85.1376, accuracy: 30 });
  await stubLocalDistrictFeeds(page);
  let boundaryRequests = 0;
  page.on('request', r => { if (isDistrictBoundariesUrl(r.url())) boundaryRequests++; });
  await page.goto('/district/saran');
  await expect(page.getByRole('button', { name: 'जिला चुनें', exact: true })).toContainText('सारण');
  await expect(page).toHaveURL('/district/saran');
  expect(boundaryRequests).toBe(0);
});

for (const failure of [
  { name: 'timeout', code: 3 },
  { name: 'position unavailable', code: 2 },
] as const) {
  test(`district geolocation ${failure.name} leaves usable default feed without saving`, async ({ page }) => {
    await page.addInitScript(code => {
      Object.defineProperty(navigator, 'permissions', { value: { query: async () => ({ state: 'prompt' }) } });
      Object.defineProperty(navigator, 'geolocation', {
        value: {
          getCurrentPosition(_: unknown, reject: (error: { code: number }) => void) {
            const n = Number(sessionStorage.getItem('test-location-error-calls') || '0');
            sessionStorage.setItem('test-location-error-calls', String(n + 1));
            reject({ code });
          }
        }
      });
    }, failure.code);
    const news = { slug: 'fallback-news', title: 'डिफ़ॉल्ट फ़ीड खबर', summary: 'सारांश', category: 'बिहार', categorySlug: 'bihar', district: null, districtSlug: null, featuredMediaId: null, imageAlt: null, publishedAt: new Date().toISOString(), isBreakingNews: false, isFeatured: true };
    await stubLocalDistrictFeeds(page);
    await page.route('**/api/v1/homepage', route => route.fulfill({ json: { featured: [news], breaking: [], latest: [news] } }));
    let boundariesRequests = 0;
    page.on('request', request => {
      if (isDistrictBoundariesUrl(request.url())) boundariesRequests++;
    });
    await page.goto('/');
    await expect.poll(() => page.evaluate(() => sessionStorage.getItem('test-location-error-calls'))).toBe('1');
    await expect(page).toHaveURL('/');
    await expect(page.getByRole('heading', { name: news.title, exact: true }).first()).toBeVisible();
    expect(await page.evaluate(() => localStorage.getItem('khabarwa.local-district'))).toBeNull();
    expect(boundariesRequests).toBe(0);
    await page.reload();
    await expect(page.getByRole('button', { name: 'जिला चुनें', exact: true })).toBeEnabled();
    await expect(page).toHaveURL('/');
    expect(await page.evaluate(() => sessionStorage.getItem('test-location-error-calls'))).toBe('1');
  });
}

test('saved manual district selection persists across reload and navigation without fetching location', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, 'permissions', { value: { query: async () => ({ state: 'granted' }) } });
    Object.defineProperty(navigator, 'geolocation', {
      value: {
        getCurrentPosition() {
          const n = Number(sessionStorage.getItem('test-location-saved-calls') || '0');
          sessionStorage.setItem('test-location-saved-calls', String(n + 1));
        }
      }
    });
  });
  await stubLocalDistrictFeeds(page);
  await page.route('**/api/v1/news/latest**', route => route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 20 } }));
  let boundariesRequests = 0;
  page.on('request', request => {
    if (isDistrictBoundariesUrl(request.url())) boundariesRequests++;
  });
  await page.goto('/latest');
  const selector = page.getByRole('button', { name: 'जिला चुनें', exact: true });
  await expect(selector).toBeEnabled();
  await selector.click();
  await page.locator('[role="option"][data-option-value="saran"]').click();
  await expect(page).toHaveURL('/district/saran');
  await page.reload();
  await expect(page).toHaveURL('/district/saran', { timeout: 15_000 });
  await expect(selector).toContainText('सारण');
  await page.goto('/');
  await expect(page).toHaveURL('/district/saran', { timeout: 15_000 });
  await expect(selector).toContainText('सारण');
  expect(await page.evaluate(() => localStorage.getItem('khabarwa.local-district'))).toBe('saran');
  expect(boundariesRequests).toBe(0);
  expect(await page.evaluate(() => sessionStorage.getItem('test-location-saved-calls'))).toBeNull();
});

for (const view of [
  { width: 320, height: 700, theme: 'light' },
  { width: 390, height: 844, theme: 'dark' },
  { width: 1280, height: 900, theme: 'dark' }
]) {
  test(`public footer stays compact at ${view.width}px in ${view.theme}`, async ({ page }, info) => {
    await page.setViewportSize({ width: view.width, height: view.height });
    await page.addInitScript(theme => localStorage.setItem('khabarwa.theme', theme), view.theme);
    await page.route('**/api/v1/masters/**', route => route.fulfill({ json: [] }));
    await page.route('**/api/v1/site/settings', route => route.fulfill({
      json: {
        profile: { brandName: 'खबरवा', tagline: 'अपनी मिट्टी, अपनी खबर।', publisherName: '', contactEmail: '', grievanceEmail: '', grievanceOfficer: '', officeAddress: '', facebookUrl: 'https://www.facebook.com/khabarwa', instagramUrl: 'https://www.instagram.com/khabarwa', version: 0 },
        publishedPolicyKeys: ['privacy-policy', 'terms', 'corrections-policy', 'grievance-policy']
      }
    }));
    const now = new Date().toISOString();
    const news = { slug: 'footer-test', title: 'बिहार की खबर', summary: 'समाचार का सारांश', category: 'बिहार', categorySlug: 'bihar', district: null, districtSlug: null, featuredMediaId: null, imageAlt: null, publishedAt: now, isBreakingNews: false, isFeatured: false };
    await page.route('**/api/v1/news/footer-test', route => route.fulfill({ json: { news, content: 'यह बिहार की एक परीक्षण खबर है।', seoTitle: '', seoDescription: '', eventAt: null, updatedAt: now, imageCredit: null, tags: [], sources: [], related: [], corrections: [] } }));
    await page.goto('/news/footer-test');
    await expect(page.getByRole('heading', { name: news.title, exact: true })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('data-theme', view.theme);
    const footer = page.getByRole('contentinfo');
    const newsGroup = footer.getByRole('navigation', { name: 'खबरें', exact: true });
    const infoGroup = footer.getByRole('navigation', { name: 'खबरवा के बारे में' });
    const joinGroup = footer.getByRole('navigation', { name: 'जुड़ें' });
    await expect(infoGroup.getByRole('link', { name: 'गोपनीयता नीति' })).toHaveAttribute('href', 'privacy-policy');
    await expect(infoGroup.getByRole('link', { name: 'शिकायत निवारण नीति' })).toHaveAttribute('href', 'grievance-policy');
    await expect(newsGroup.getByRole('link', { name: 'स्थानीय खबरें' })).toHaveAttribute('href', 'local-news');
    await expect(joinGroup.getByRole('link', { name: 'संपादकीय लॉगिन' })).toHaveAttribute('href', 'login');
    await expect(joinGroup.getByRole('link', { name: 'Facebook' })).toBeVisible();
    await expect(joinGroup.getByRole('link', { name: 'Instagram' })).toBeVisible();
    const left = await newsGroup.boundingBox();
    const right = await footer.getByRole('navigation', { name: 'प्रदेश और जिले' }).boundingBox();
    expect(Math.abs(left!.y - right!.y)).toBeLessThan(2);
    expect(right!.x).toBeGreaterThan(left!.x + 80);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
    if (view.width < 640) {
      expect((await footer.boundingBox())!.height).toBeLessThan(460);
      await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
      const copyright = footer.getByText(/©/);
      const bottomNav = page.getByRole('navigation', { name: 'मोबाइल नेविगेशन' });
      await expect.poll(async () => {
        const row = (await copyright.boundingBox())!;
        return row.y + row.height < (await bottomNav.boundingBox())!.y;
      }).toBe(true);
    }
    await footer.screenshot({ path: info.outputPath('footer.png'), animations: 'disabled' });
  });
}

for (const variant of [
  { width: 1440, height: 900, theme: 'light', reduced: false, legacy: false },
  { width: 390, height: 700, theme: 'dark', reduced: true, legacy: false },
  { width: 768, height: 780, theme: 'light', reduced: false, legacy: true },
] as const) {
  test(`shared drawer at ${variant.width}px: footer, dismissal and focus${variant.legacy ? ' with older dialog JS' : ''}`, async ({ page }, info) => {
    await page.setViewportSize(variant);
    if (variant.legacy) {
      await page.route('**/js/dialog.js?v=2', route => route.fulfill({
        contentType: 'application/javascript',
        body: 'export function syncDialog(el, open) { if (open && !el.open) el.showModal(); else if (!open && el.open) el.close(); }',
      }));
    }
    if (variant.reduced) await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.addInitScript(theme => localStorage.setItem('khabarwa.theme', theme), variant.theme);
    const user = { id: 'a12b34c5-1234-4321-9876-123456789abc', email: 'preview@example.test', displayName: 'Editorial Preview', role: 'SuperAdmin' };
    const session = { accessToken: 'fixture', refreshToken: 'fixture', accessTokenExpiresAt: new Date(Date.now() + 3600000).toISOString(), user };
    for (const path of ['login', 'refresh', 'me'])
      await page.route(`**/api/v1/auth/${path}`, route => route.fulfill({ json: path === 'me' ? user : session }));
    await page.route('**/api/v1/editorial/overview', route => route.fulfill({ json: { states: 1, divisions: 9, districts: 38, categories: 14 } }));
    await page.route('**/api/v1/admin/masters/categories', route => route.fulfill({
      json: [{
        id: '00000000-0000-4000-7000-000000000001', name: 'Local News', nameHindi: 'स्थानीय खबरें', slug: 'local-news', isActive: true, sortOrder: 1
      }]
    }));
    await page.goto('/login');
    await page.getByLabel('Email address').fill(user.email);
    await page.getByLabel('Password', { exact: true }).fill('fixture-password');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page).toHaveURL(/\/admin\/dashboard$/);
    await page.goto('/admin/categories');
    const opener = page.getByRole('button', { name: 'Add category' });
    await opener.click();
    const drawer = page.getByRole('dialog', { name: 'Add category' });
    const footer = drawer.locator('footer');
    await expect(drawer).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('data-theme', variant.theme);
    await expect(footer.getByRole('button', { name: 'Cancel', exact: true })).toBeVisible();
    const save = footer.getByRole('button', { name: 'Save', exact: true });
    await expect(save).toBeVisible();
    expect(await save.evaluate(el => (el as HTMLButtonElement).form?.id)).toBe('category-drawer-form');
    await expect(drawer).toHaveCSS('animation-name', variant.reduced ? 'none' : 'kw-drawer-in');
    await drawer.getByLabel('English name').fill('Local news');
    await drawer.getByLabel('Hindi name').fill('स्थानीय खबरें');
    await drawer.getByLabel('Slug', { exact: true }).fill('local-news');
    await page.screenshot({ path: info.outputPath(`khabarwa-drawer-${variant.width}-${variant.theme}.png`), animations: 'disabled' });
    const [panel, action] = await Promise.all([drawer.boundingBox(), save.boundingBox()]);
    expect(action!.x + action!.width).toBeGreaterThan(panel!.x + panel!.width - 32);
    expect(action!.y + action!.height).toBeGreaterThan(panel!.y + panel!.height - 32);
    if (variant.legacy) await drawer.getByRole('button', { name: 'Close dialog' }).click();
    else await page.mouse.click(variant.width > 639 ? 16 : 4, 100);
    await expect(drawer).toBeHidden();
    await expect(opener).toBeFocused();
    await opener.click();
    await expect(drawer).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();

    for (const name of ['Close dialog', 'Cancel']) {
      await opener.click();
      await expect(drawer).toBeVisible();
      await drawer.getByRole('button', { name, exact: true }).click();
      await expect(drawer).toBeHidden();
      await expect(opener).toBeFocused();
    }

    if (variant.width > 639 && !variant.legacy) {
      await page.route('**/api/v1/admin/integration/**', route => {
        const path = new URL(route.request().url()).pathname;
        const json = path.endsWith('/overview') ? { activeKeys: 0, ingestedArticles: 0, pendingApproval: 0 }
          : path.endsWith('/logs') ? { items: [], total: 0, page: 1, pageSize: 20 } : [];
        return route.fulfill({ json });
      });
      await page.goto('/admin/integration');
      await page.getByRole('button', { name: 'Create MCP key' }).click();
      const integration = page.getByRole('dialog', { name: 'Create MCP access key' });
      await expect(integration.locator('footer').getByRole('button', { name: 'Generate MCP key' })).toBeVisible();
      await integration.getByLabel('Key name').fill('Editorial draft intake');
      await page.screenshot({ path: info.outputPath('khabarwa-drawer-integration.png'), animations: 'disabled' });
      await integration.getByRole('button', { name: 'Cancel', exact: true }).click();
      await expect(integration).toBeHidden();
      await page.getByRole('button', { name: 'Usage guide' }).click();
      const guide = page.getByRole('dialog', { name: 'API & MCP usage guide' });
      await expect(guide.locator('footer').getByRole('button', { name: 'Close', exact: true })).toBeVisible();
      await guide.getByRole('button', { name: 'Close dialog' }).click();
      await expect(guide).toBeHidden();
    }
  });
}

// The compact public presentation is shared across every public route template.
// Mock public API data only; no production credentials or writes.
for (const view of [{ width: 390, height: 844, theme: 'light' }, { width: 1440, height: 900, theme: 'dark' }]) {
  test(`V3 compact public route audit ${view.width}px ${view.theme}`, async ({ page }, info) => {
    test.setTimeout(180000);
    await page.setViewportSize({ width: view.width, height: view.height });
    await page.addInitScript(theme => {
      localStorage.setItem('khabarwa.theme', theme);
      localStorage.setItem('khabarwa.local-district', '__statewide__');
    }, view.theme);
    const now = new Date().toISOString();
    const region = { id: '00000000-0000-4000-3000-000000000001', parentId: null, name: 'Patna', nameHindi: 'पटना', slug: 'patna', isActive: true };
    const state = { ...region, id: '00000000-0000-4000-1000-000000000001', name: 'Bihar', nameHindi: 'बिहार', slug: 'bihar' };
    const cat = { id: '00000000-0000-4000-7000-000000000003', name: 'Education', nameHindi: 'शिक्षा', slug: 'education', isActive: true, sortOrder: 1 };
    const article = { slug: 'v3-audit', title: 'बिहार का परीक्षण समाचार', summary: 'समाचार का सारांश', category: 'शिक्षा', categorySlug: 'education', district: 'पटना', districtSlug: 'patna', featuredMediaId: null, imageAlt: null, publishedAt: now, isBreakingNews: true, isFeatured: true };
    const article2 = { ...article, slug: 'v3-career', title: 'रोजगार की मुख्य खबर', category: 'रोजगार', categorySlug: 'jobs', isFeatured: false };
    const article3 = { ...article, slug: 'v3-local', title: 'स्थानीय विकास की खबर', category: 'जनसमस्याएं', categorySlug: 'civic-affairs', isFeatured: false };
    const stories = [article, article2, article3];
    await page.route('**/api/v1/masters/**', r => {
      const url = new URL(r.request().url()); return r.fulfill({ json: url.pathname.endsWith('/District') ? [region] : url.pathname.endsWith('/State') ? [state] : url.pathname.endsWith('/categories') ? [cat] : [] });
    });
    await page.route('**/api/v1/site/settings', r => r.fulfill({ json: { profile: { brandName: 'खबरवा', tagline: 'अपनी मिट्टी, अपनी खबर।', publisherName: '', contactEmail: '', grievanceEmail: '', grievanceOfficer: '', officeAddress: '', facebookUrl: '', instagramUrl: '', version: 0 }, publishedPolicyKeys: ['privacy-policy', 'terms', 'corrections-policy', 'grievance-policy'] } }));
    await page.route('**/api/v1/site/policies/**', r => r.fulfill({ json: { key: new URL(r.request().url()).pathname.split('/').pop(), title: 'परीक्षण नीति', body: 'नीति की जानकारी।', isPublished: true, version: 1, updatedAt: now } }));
    await page.route('**/api/v1/grievances/availability', r => r.fulfill({ json: { enabled: false } }));
    await page.route('**/api/v1/advertisements/active', r => r.fulfill({ json: [] }));
    await page.route('**/api/v1/homepage', r => r.fulfill({ json: { featured: stories, latest: stories, breaking: [article], trending: stories } }));
    await page.route('**/api/v1/news/**', r => { const path = new URL(r.request().url()).pathname; return r.fulfill({ json: path.endsWith('/v3-audit') ? { news: article, content: 'बिहार की एक परीक्षण खबर।', seoTitle: '', seoDescription: '', eventAt: null, updatedAt: now, imageCredit: null, tags: [], sources: [], related: [article2], corrections: [] } : path.endsWith('/view') ? {} : { items: stories, total: 3, page: 1, pageSize: 20 } }) });
    const routes = ['/', '/latest', '/breaking', '/trending', '/category/education', '/state/bihar', '/district/patna', '/subdivision/00000000-0000-4000-3000-000000000001', '/block/00000000-0000-4000-3000-000000000001', '/search?q=Bihar', '/news/v3-audit', '/local-news', '/about', '/contact', '/editorial-policy', '/grievances', '/privacy-policy', '/terms', '/corrections-policy', '/grievance-policy'];
    for (const path of routes) {
      await page.goto(path);
      await expect(page.locator('main h1')).toBeVisible();
      await expect(page.locator('.kwp-mast')).toBeVisible();
      await expect(page.locator('footer.kwp-footer')).toBeVisible();
      await expect(page.locator('html')).toHaveAttribute('data-theme', view.theme);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
      if (['/', '/latest', '/news/v3-audit', '/local-news', '/grievances'].includes(path))
        await page.screenshot({ path: info.outputPath('v3-' + view.width + '-' + (path === '/' ? 'home' : path.replaceAll('/', '-')) + '.png'), fullPage: true, animations: 'disabled' });
    }
  });
}

test('public header search shows dynamic live suggestions and updates /search route', async ({ page }) => {
  await stubPublicHome(page);
  const now = new Date().toISOString();
  const patnaNews = { slug: 'patna-metro-update', title: 'पटना मेट्रो के नए स्टेशन का काम तेज़', summary: 'सारांश', category: 'बिहार', categorySlug: 'bihar', district: 'पटना', districtSlug: 'patna', featuredMediaId: null, imageAlt: null, publishedAt: now, isBreakingNews: false, isFeatured: true };
  const saranNews = { slug: 'saran-highway-news', title: 'सारण में नई सड़क परियोजना को मंजूरी', summary: 'सारांश', category: 'विकास', categorySlug: 'development', district: 'सारण', districtSlug: 'saran', featuredMediaId: null, imageAlt: null, publishedAt: now, isBreakingNews: false, isFeatured: false };
  await page.route('**/api/v1/news/**', route => {
    const url = new URL(route.request().url());
    if (url.pathname.endsWith('/patna-metro-update')) {
      return route.fulfill({ json: { news: patnaNews, content: 'विस्तृत रिपोर्ट।', seoTitle: '', seoDescription: '', eventAt: null, updatedAt: now, imageCredit: null, tags: [], sources: [], related: [], corrections: [] } });
    }
    if (url.pathname.endsWith('/view')) return route.fulfill({ json: {} });
    const q = (url.searchParams.get('q') ?? '').trim();
    const items = q.includes('सारण') ? [saranNews] : q.includes('पटना') ? [patnaNews] : [];
    return route.fulfill({ json: { items, total: items.length, page: 1, pageSize: Number(url.searchParams.get('pageSize') ?? '20') } });
  });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto('/');
  const input = page.locator('#public-search input[type="search"]');
  await input.fill('पटना');
  const results = page.locator('#public-search-results');
  await expect(results).toBeVisible();
  await expect(results.getByRole('link', { name: /पटना मेट्रो/ })).toBeVisible();
  await expect(results.getByRole('button', { name: /सभी 1 नतीजे देखें/ })).toBeVisible();
  await results.getByRole('link', { name: /पटना मेट्रो/ }).click();
  await expect(page).toHaveURL('/news/patna-metro-update');
  await expect(results).toBeHidden();

  await page.goto('/search?q=' + encodeURIComponent('पटना'));
  await expect(page.getByRole('heading', { name: patnaNews.title })).toBeVisible();
  await input.fill('सारण');
  await expect(page).toHaveURL(/\/search\?q=/);
  await expect(page.getByRole('heading', { name: saranNews.title })).toBeVisible();
  await expect(results).toBeHidden();

  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/');
  await page.locator('.kwp-search-toggle').click();
  await expect(input).toBeVisible();
  await input.fill('पटना');
  await expect(results.getByRole('link', { name: /पटना मेट्रो/ })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
});
