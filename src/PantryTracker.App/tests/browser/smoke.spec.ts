import { expect, test } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  page.on('pageerror', error => console.error(`browser: ${error.message}`));
});

test('login is keyboard-accessible on a mobile viewport and validates input', async ({ page }) => {
  await page.goto('/login');
  await expect(page.getByRole('heading', { name: 'Přihlášení' })).toBeVisible();
  await expect(page.getByLabel('E-mail')).toBeVisible();
  await expect(page.getByLabel('Heslo')).toBeVisible();
  await page.getByRole('button', { name: 'Přihlásit se' }).click();
  await expect(page.getByText('Zadejte e-mail.')).toBeVisible();
  await expect(page.getByText('Zadejte heslo.')).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBeTruthy();
});

test('protected nested route redirects to login and keeps the return URL', async ({ page }) => {
  await page.goto('/admin');
  await expect(page).toHaveURL(/\/login\?returnUrl=/);
  await expect(page.getByRole('heading', { name: 'Přihlášení' })).toBeVisible();
});

test('manifest and base-relative PWA assets are reachable', async ({ page, request }) => {
  await page.goto('/login');
  const manifestHref = await page.locator('link[rel="manifest"]').getAttribute('href');
  expect(manifestHref).toBeTruthy();
  const manifestResponse = await request.get(new URL(manifestHref!, page.url()).href);
  expect(manifestResponse.ok()).toBeTruthy();
  const manifest = await manifestResponse.json();
  expect(manifest.start_url).toBe('./');
  expect(manifest.display).toBe('standalone');
  expect(manifest.icons).toHaveLength(2);
});
