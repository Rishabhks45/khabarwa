import { test, expect } from '@playwright/test';

test('published production package boots WASM and authenticates with real API', async ({page}, info) => {
  const email=process.env.KHABARWA_RELEASE_EMAIL;
  const password=process.env.KHABARWA_RELEASE_PASSWORD;
  if(!email||!password)throw new Error('Disposable release fixture credentials are required.');
  const errors:string[]=[];
  page.on('pageerror',error=>errors.push(error.name));
  const document=await page.goto('/');
  expect(document?.headers()['permissions-policy']).toContain('geolocation=(self)');
  const themeToggle=page.getByRole('button',{name:/^(डार्क|लाइट) मोड चालू करें$/});
  await expect(themeToggle).toBeEnabled({timeout:60_000});
  const initialTheme=await page.locator('html').getAttribute('data-theme');
  expect(['light','dark']).toContain(initialTheme);
  await themeToggle.click();
  await expect(page.locator('html')).toHaveAttribute('data-theme',initialTheme==='dark'?'light':'dark');
  await themeToggle.click();
  await expect(page.locator('html')).toHaveAttribute('data-theme',initialTheme!);
  await expect(page.getByText('अभी कोई खबर प्रकाशित नहीं हुई है।',{exact:true})).toBeVisible({timeout:20_000});
  await page.screenshot({path:info.outputPath('public-home.png'),animations:'disabled'});
  await page.goto('/login');
  await expect(page.getByRole('heading',{name:'Editorial sign in'})).toBeVisible();
  await page.getByLabel('Email address').fill(email);
  await page.getByLabel('Password',{exact:true}).fill(password);
  const [response]=await Promise.all([
    page.waitForResponse(r=>r.url().endsWith('/api/v1/auth/login')&&r.request().method()==='POST'),
    page.getByRole('button',{name:'Sign in'}).click()
  ]);
  expect(response.status()).toBe(200);
  await expect(page.getByRole('heading',{name:'Admin dashboard',exact:true})).toBeVisible({timeout:30_000});
  await page.screenshot({path:info.outputPath('admin-dashboard.png'),animations:'disabled'});
  await page.reload();
  await expect(page.getByRole('heading',{name:'Admin dashboard',exact:true})).toBeVisible({timeout:30_000});
  await page.goto('/account/profile');
  await expect(page.getByLabel('Display name')).toHaveValue('Release Admin',{timeout:20_000});
  expect(errors).toEqual([]);
});
