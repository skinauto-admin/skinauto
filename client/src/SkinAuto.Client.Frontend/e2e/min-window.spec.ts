import { test, expect } from '@playwright/test';
import { mockApi } from './support/appMocks';

// The shell's smallest window (SetMinSize in ShellRuntimeConfiguration). There the sidebar is a 64px rail, and the profile
// menu once opened inside it - names cut to nothing - while the page scrolled around a list that scrolls on its own.
test.use({ viewport: { width: 640, height: 560 } });

test.beforeEach(async ({ page }) => {
  await mockApi(page);
  await page.goto('/?s=test');
  await page.getByPlaceholder(/Search by name/).waitFor({ timeout: 20000 });
});

test('the buying page has one scrolling list, not a scrolling page around it', async ({ page }) => {
  const pageOverflow = await page
    .locator('main .overflow-y-auto')
    .first()
    .evaluate((e) => e.scrollHeight - e.clientHeight);
  const listHeight = await page
    .locator('main [class*="flex-1 overflow-y-auto"]')
    .last()
    .evaluate((e) => e.clientHeight);

  expect(pageOverflow).toBeLessThanOrEqual(1);
  expect(listHeight).toBeGreaterThan(100);
});

test('the profile menu is wide enough to read outside the narrow sidebar', async ({ page }) => {
  await page.getByRole('button', { name: 'Switch profile' }).click();

  const menu = page.getByRole('menu');
  await expect(menu.getByRole('menuitem', { name: 'Rename' })).toBeVisible();
  expect((await menu.boundingBox())!.width).toBeGreaterThan(200);
});

// The tightening is for the smallest windows only: a maximised laptop window keeps the balance and stat cards.
test('a maximised laptop window keeps the stat cards', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 680 });

  await expect(page.getByText('Active watches')).toBeVisible();
});
