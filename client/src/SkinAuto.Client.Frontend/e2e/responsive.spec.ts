import { test, expect, type Page } from '@playwright/test';
import { mockApi } from './support/appMocks';

const viewports = [
  { name: 'wide-1440', width: 1440, height: 900 },
  { name: 'desktop-1280', width: 1280, height: 800 },
  { name: 'laptop-1024', width: 1024, height: 768 },
  { name: 'small-860', width: 860, height: 760 },
  { name: 'narrow-680', width: 680, height: 720 },
  { name: 'slim-520', width: 520, height: 720 },
  { name: 'xslim-420', width: 420, height: 740 }
];

const buyItems = [
  {
    id: '1',
    operator: 'tm',
    ref: 'Cs2',
    group: 'CS2',
    imageUrl: null,
    marketUrl: null,
    name: 'AK-47 | Redline (Field-Tested) — extra long display name to stress the row',
    marketHashName: 'AK-47 | Redline (Field-Tested)',
    phase: null,
    currency: 'usd',
    currencyMismatch: false,
    basePrice: 10.5,
    maxPrice: 12.25,
    capped: true,
    undercut: true,
    priceStep: 0.01,
    quantity: 3,
    snipeEnabled: true,
    snipePrice: 10.5,
    enabled: true,
    active: true
  },
  {
    id: '2',
    operator: 'tm',
    ref: 'Cs2',
    group: 'CS2',
    imageUrl: null,
    marketUrl: null,
    name: '★ Karambit | Doppler (Factory New)',
    marketHashName: '★ Karambit | Doppler (Factory New)',
    phase: 'phase3',
    currency: 'usd',
    currencyMismatch: true,
    basePrice: 900,
    maxPrice: 1000,
    capped: false,
    undercut: false,
    priceStep: 1,
    quantity: 0,
    snipeEnabled: false,
    snipePrice: 900,
    enabled: true,
    active: false
  }
];

const market = { '1': { price: 10.7, bid: 10.4 }, '2': { price: 980, bid: 955 } };

async function mockStressedApi(page: Page) {
  await mockApi(page);
  await page.route('**/api/buying/market*', (route) =>
    route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(market) })
  );
  await page.route('**/api/buying', (route) =>
    route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(buyItems) })
  );
}

function horizontalOverflow(page: Page) {
  return page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
}

for (const vp of viewports) {
  test(`responsive @ ${vp.name}`, async ({ page }) => {
    await mockStressedApi(page);
    await page.setViewportSize({ width: vp.width, height: vp.height });
    await page.goto('/?s=test');

    await page.getByRole('link', { name: 'Buying' }).waitFor({ timeout: 15000 });
    await page.screenshot({ path: `e2e/screens/${vp.name}-buying.png` });
    expect.soft(await horizontalOverflow(page), `page overflow @ ${vp.name}`).toBeLessThanOrEqual(0);

    await page.getByRole('button', { name: /Add item/i }).click();
    await page.getByLabel(/Market item link/i).fill('https://example.com/not-a-market');
    await page.getByLabel(/Market item link/i).press('Enter');
    // Proves the validation error actually renders in the production bundle (the reported bug).
    await page.getByText(/No supported market recognises that link/).waitFor({ timeout: 5000 });
    await page.waitForTimeout(300);
    await page.screenshot({ path: `e2e/screens/${vp.name}-dialog.png` });
    await page.getByRole('button', { name: /Cancel/i }).click();

    await page.getByRole('link', { name: 'Operators' }).click();
    await page.getByText('market.com').first().waitFor({ timeout: 15000 });
    await page.getByRole('button', { name: /market\.com settings/ }).click();
    // Exact: the "A market API key is stored" pill matches the label as a substring.
    await page.getByText('Market API key', { exact: true }).waitFor({ timeout: 5000 });
    await page.screenshot({ path: `e2e/screens/${vp.name}-operators.png`, fullPage: true });
    expect.soft(await horizontalOverflow(page), `operators overflow @ ${vp.name}`).toBeLessThanOrEqual(0);

    await page.getByRole('link', { name: 'Settings' }).click();
    await page.getByText('Danger zone').waitFor({ timeout: 15000 });
    await page.screenshot({ path: `e2e/screens/${vp.name}-settings.png`, fullPage: true });
    expect.soft(await horizontalOverflow(page), `settings overflow @ ${vp.name}`).toBeLessThanOrEqual(0);
  });
}
