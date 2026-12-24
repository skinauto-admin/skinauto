import { test, expect } from '@playwright/test';
import { mockApi } from './support/appMocks';

// Regression guard: the document itself must never scroll — only the in-page content region owns a scrollbar.
// A stray position:absolute descendant (e.g. an sr-only file input with no positioned ancestor) used to stretch
// the document to the length of the whole page, producing a second scrollbar.
test('settings page does not produce a document-level scrollbar', async ({ page }) => {
  await mockApi(page);
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.goto('/?s=test#/settings');
  await page.getByText('Danger zone').waitFor({ timeout: 20000 });
  await page.waitForTimeout(300);

  const documentOverflow = await page.evaluate(
    () => document.documentElement.scrollHeight - document.documentElement.clientHeight
  );
  expect(documentOverflow).toBeLessThanOrEqual(1);
});
