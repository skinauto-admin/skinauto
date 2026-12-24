import { test, expect, type Locator } from '@playwright/test';
import { cardFor, heldTradeLog, mockApi, settle } from './support/appMocks';

// Captures the step-by-step shots used by the public docs. These are cropped to the panel or dialog
// being explained rather than the whole window: a 450px dialog shown in ~700px of prose reads at
// roughly 1:1, where a full 1280px window shrunk into the same column does not.
const OUT = '../../../web/public/screenshots/docs';

test.use({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 });

async function shoot(target: Locator, name: string) {
  await expect(target).toBeVisible({ timeout: 20000 });
  // A dialog sits on a dimmed full-screen overlay, so the pixels outside its rounded corners come
  // out dark and read as black notches once the docs page rounds the image again. Flatten the
  // overlay to the page background first so those corners blend. Matched on the overlay's structure
  // rather than its tint -- the dialogs use bg-black/40 and bg-ink/50 for the same thing.
  await target.page().addStyleTag({
    content: '.fixed.inset-0.z-50{background-color:var(--color-canvas)!important;backdrop-filter:none!important}'
  });
  await settle(target.page());
  await target.screenshot({ path: `${OUT}/${name}.png` });
}

const pasted = [
  'AK-47 | Redline (Field-Tested)',
  'AWP | Asiimov (Field-Tested)',
  'M4A1-S | Printstream (Minimal Wear)'
];

test('buy and sell item dialogs', async ({ page }) => {
  await mockApi(page);
  // Registered after mockApi, so these win: the shot shows a batch of resolved links rather than three dead ones.
  await page.route('**/api/operators/resolve**', (route) => {
    const link = new URL(route.request().url()).searchParams.get('link') ?? '';
    const name = pasted[Number(link.split('#').pop())];
    return route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        operator: 'tm',
        status: 'ready',
        marketHashName: name,
        variant: null,
        operatorRef: 'Cs2',
        group: 'CS2',
        imageUrl: null,
        marketUrl: link
      })
    });
  });
  await page.route('**/api/buying/item-info**', (route) =>
    route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ min: 18.4, max: 24.9, average: 21.15, sales: [] })
    })
  );
  await page.goto('/?s=test');

  await page.getByRole('button', { name: /Add item/i }).click();
  const link = page.getByLabel(/Market item link/i);
  for (const index of pasted.keys()) {
    await link.fill(`https://market.csgo.com/en/item#${index}`);
    await link.press('Enter');
  }
  await expect(page.getByRole('button', { name: 'Add 3 items' })).toBeEnabled();
  await shoot(cardFor(page, 'Add watch item'), 'buy-item-dialog');
  await page.getByRole('button', { name: /Cancel/i }).click();

  await page.getByRole('link', { name: 'Selling' }).click();
  await page.getByRole('button', { name: /List item/i }).click();
  await page.getByRole('checkbox', { name: 'AWP | Asiimov (Field-Tested)' }).check();
  await page.getByRole('checkbox', { name: 'USP-S | Kill Confirmed (Factory New)' }).check();
  await page.getByRole('button', { name: 'Next: 2 items' }).click();
  await expect(page.getByRole('button', { name: 'Add 2 items' })).toBeEnabled();
  await shoot(cardFor(page, 'List item'), 'sell-item-dialog');
});

// The operator card's head is a button, not a heading, so cardFor can't find it. Expanded it is also
// taller than the default viewport, and an element screenshot that has to scroll stitches the docked
// activity strip into the bottom of the shot -- hence the taller viewport and the collapse.
test('operator card', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 1300 });
  await mockApi(page);
  await page.goto('/?s=test');
  await page
    .getByRole('button', { name: /Activity/i })
    .first()
    .click();
  await page.getByRole('link', { name: 'Operators' }).click();
  await page.getByRole('button', { name: 'Show market.com settings' }).click();
  const card = page
    .getByRole('button', { name: 'Hide market.com settings' })
    .locator('xpath=ancestor::div[contains(@class,"rounded-card")][1]');
  await shoot(card, 'operator-card');
});

test('connect steam', async ({ page }) => {
  await mockApi(page, { steamStatus: { connected: false, linked: false, backupsAcknowledged: false } });
  await page.goto('/?s=test');
  await page.getByRole('link', { name: 'Steam', exact: true }).click();
  await shoot(cardFor(page, 'Connect Steam'), 'connect-steam');
});

test('auto-confirm opt-in and its trade hold', async ({ page }) => {
  await mockApi(page, { steamStatus: { linked: false, backupsAcknowledged: false } });
  await page.goto('/?s=test');
  await page.getByRole('link', { name: 'Steam', exact: true }).click();
  await shoot(cardFor(page, 'Enable auto-confirm (optional)'), 'enable-auto-confirm');

  await page.getByRole('button', { name: 'Enable auto-confirm' }).click();
  await shoot(cardFor(page, 'Link your Steam account'), 'trade-hold-consent');
});

// An encrypted file is chosen so the shot shows every field the import can ask for. That makes the panel taller than
// the default viewport, and a screenshot that has to scroll stitches in whatever sits below it.
test('maFile import', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 1300 });
  await mockApi(page, { steamStatus: { linked: false, backupsAcknowledged: false } });
  await page.goto('/?s=test');
  await page.getByRole('link', { name: 'Steam', exact: true }).click();
  await page.getByRole('button', { name: 'Import .maFile instead' }).click();
  await page.getByLabel('.maFile').setInputFiles({
    name: '76561198000000000.maFile',
    mimeType: 'application/octet-stream',
    buffer: Buffer.from('c2VjcmV0')
  });
  await page.getByLabel('manifest.json').setInputFiles({
    name: 'manifest.json',
    mimeType: 'application/json',
    buffer: Buffer.from('{"encrypted":true,"entries":[]}')
  });
  await page.getByLabel('SDA passphrase').fill('passphrase');
  await page.getByLabel('I understand and accept the risk').check();
  await shoot(cardFor(page, 'Import a .maFile'), 'import-mafile');
});

test('backup gate', async ({ page }) => {
  await mockApi(page, { steamStatus: { backupsAcknowledged: false } });
  await page.goto('/?s=test');
  await page.getByRole('link', { name: 'Steam', exact: true }).click();
  await shoot(cardFor(page, 'Save your backups'), 'backup-gate');
});

test('trade confirmation log', async ({ page }) => {
  await mockApi(page);
  await page.goto('/?s=test');
  await page.getByRole('link', { name: 'Steam', exact: true }).click();
  await shoot(cardFor(page, 'Confirmations'), 'trade-log');
});

test('manual review of a held confirmation', async ({ page }) => {
  await mockApi(page, { tradeLog: heldTradeLog });
  await page.goto('/?s=test');
  await page.getByRole('link', { name: 'Steam', exact: true }).click();
  await shoot(cardFor(page, 'Needs review'), 'manual-review');

  await page.getByRole('button', { name: 'Allow' }).click();
  await shoot(cardFor(page, 'Approve this confirmation?'), 'manual-review-confirm');
});
