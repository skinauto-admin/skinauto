import { test, expect, type Page } from '@playwright/test';
import { mockApi } from './support/appMocks';

// The per-venue totals cards: venue name left, count marker and money right, one line per venue and currency. Captured
// with data and empty, because the two states render through different branches and only the populated one exercises
// the money formatter.
const OUT = 'e2e/screens';

async function shot(page: Page, link: string, name: string) {
  await page.getByRole('link', { name: link }).click();
  const card = page.getByText(link === 'Buying' ? 'Purchases today' : 'Sales today');
  await card.waitFor({ timeout: 15000 });
  // The stat grid stacks to one column below sm, which puts the cards under the fold - a plain viewport shot would
  // capture the panel above them instead of the thing under test.
  await card.scrollIntoViewIfNeeded();
  await page.screenshot({ path: `${OUT}/${name}.png` });
}

for (const vp of [
  { name: 'wide-1440', width: 1440, height: 900 },
  { name: 'xslim-420', width: 420, height: 740 }
]) {
  test(`stat cards @ ${vp.name}`, async ({ page }) => {
    await mockApi(page);
    await page.setViewportSize({ width: vp.width, height: vp.height });
    await page.goto('/?s=test');

    await shot(page, 'Buying', `${vp.name}-cards-buying`);
    await shot(page, 'Selling', `${vp.name}-cards-selling`);

    // Both shipped broken once: OperatorId went over the wire as an enum, so the venue label rendered as the literal
    // i18n key, and Currency went as a record, which threw inside the money formatter and blanked the card.
    await expect(page.getByText('market.com').first()).toBeVisible();
    await expect(page.getByText(/operators\.\d+\.name/)).toHaveCount(0);
    await expect(page.getByText('$1.08')).toBeVisible();
  });
}

test('stat cards with nothing traded today', async ({ page }) => {
  await mockApi(page);
  await page.route('**/api/bot/status', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        buying: false,
        selling: false,
        lastEventAt: null,
        today: [],
        canToggleDryRun: true,
        dryRun: false
      })
    })
  );
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto('/?s=test');

  await shot(page, 'Buying', 'empty-cards-buying');
  await shot(page, 'Selling', 'empty-cards-selling');
});
