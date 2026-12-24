import { test, expect, type Locator, type Page } from '@playwright/test';
import {
  heldTradeLog,
  marketHeldTradeLog,
  marketPendingConfirmations,
  mockApi,
  type MockOverrides
} from './support/appMocks';

const viewports = [
  { name: 'wide-1440', width: 1440, height: 900 },
  { name: 'desktop-1280', width: 1280, height: 800 },
  { name: 'laptop-1024', width: 1024, height: 768 },
  { name: 'small-860', width: 860, height: 760 },
  { name: 'narrow-680', width: 680, height: 720 },
  { name: 'slim-520', width: 520, height: 720 },
  { name: 'xslim-420', width: 420, height: 740 }
];

const overflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);

// Truncated, not wrapped: one line, clipped by its container rather than spilling out of it.
async function expectSingleLineFit(locator: Locator, label: string) {
  const box = await locator.evaluate((el) => ({
    scrollWidth: el.scrollWidth,
    clientWidth: el.clientWidth,
    lines: Math.round(el.getBoundingClientRect().height / parseFloat(getComputedStyle(el).lineHeight)),
    overflowsParent:
      el.getBoundingClientRect().right > (el.parentElement?.getBoundingClientRect().right ?? Infinity) + 1
  }));
  expect.soft(box.lines, `${label} wrapped to multiple lines`).toBe(1);
  expect.soft(box.scrollWidth >= box.clientWidth, `${label} not clipped`).toBe(true);
  expect.soft(box.overflowsParent, `${label} spilled out of its container`).toBe(false);
}

async function openAuthenticator(page: Page, overrides: MockOverrides, width: number, height: number) {
  await mockApi(page, overrides);
  await page.setViewportSize({ width, height });
  await page.goto('/?s=test');
  await page.getByRole('link', { name: 'Steam', exact: true }).click();
}

for (const vp of viewports) {
  test(`held trade row fits @ ${vp.name}`, async ({ page }) => {
    await openAuthenticator(page, { tradeLog: heldTradeLog }, vp.width, vp.height);

    const sender = page.getByText('Trade with SkinBaron_Trader_2019').first();
    await expect(sender).toBeVisible({ timeout: 20000 });

    expect.soft(await overflow(page), `page overflow @ ${vp.name}`).toBeLessThanOrEqual(0);
    await expectSingleLineFit(sender, `sender @ ${vp.name}`);

    // Allow/Deny must stay reachable however narrow it gets.
    await expect(page.getByRole('button', { name: 'Allow' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Deny' })).toBeVisible();
  });

  test(`held market confirmation fits @ ${vp.name}`, async ({ page }) => {
    await openAuthenticator(
      page,
      { tradeLog: marketHeldTradeLog, pendingConfirmations: marketPendingConfirmations },
      vp.width,
      vp.height
    );

    const headline = page.getByText('Community Market').first();
    const summary = page.getByText('Purchase confirmation needed').first();
    await expect(headline).toBeVisible({ timeout: 20000 });
    await expect(summary).toBeVisible();

    expect.soft(await overflow(page), `page overflow @ ${vp.name}`).toBeLessThanOrEqual(0);
    await expectSingleLineFit(headline, `headline @ ${vp.name}`);
    await expectSingleLineFit(summary, `summary @ ${vp.name}`);

    // Steam's icon is what identifies the confirmation, so it must survive every width.
    await expect(page.locator('img').first()).toBeVisible();
    await expect(page.getByRole('button', { name: 'Allow' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Deny' })).toBeVisible();

    if (vp.width >= 1280) {
      const crowding = await page
        .locator('table')
        .evaluate((el) => el.scrollWidth - (el.parentElement?.clientWidth ?? el.scrollWidth));
      expect.soft(crowding, `trade log needs a scrollbar @ ${vp.name}`).toBeLessThanOrEqual(0);
    }
  });
}
