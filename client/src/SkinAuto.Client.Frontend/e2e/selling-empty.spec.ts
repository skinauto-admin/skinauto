import { test, expect, type Page } from '@playwright/test';
import { mockApi } from './support/appMocks';

// Regression: the Selling page's stat grid is shrink-0, so without a height floor on the panel it crushed the panel
// below its own content height - the empty-state text then painted outside the panel box and the opaque stat cards
// landed on top of it. Rectangles still did not intersect when that happened, which is why this hit-tests the text
// itself rather than measuring boxes.
const sizes = [
  { w: 1280, h: 900 },
  { w: 680, h: 720 },
  { w: 520, h: 720 },
  { w: 420, h: 740 }
];

function coverage(page: Page) {
  return page.evaluate(() => {
    const p = [...document.querySelectorAll('p')].find((el) =>
      el.textContent?.includes('List an item from your inventory')
    );
    if (!p) return { found: false, covered: true, coveredBy: 'the empty-state text never rendered' };

    const r = p.getBoundingClientRect();
    const onTop = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
    return {
      found: true,
      covered: !(onTop === p || p.contains(onTop)),
      coveredBy: onTop === p ? null : `${onTop?.tagName}.${(onTop as HTMLElement)?.className?.slice(0, 44)}`
    };
  });
}

for (const size of sizes) {
  test(`the empty Selling panel stays visible @ ${size.w}x${size.h}`, async ({ page }) => {
    await mockApi(page);
    await page.route('**/api/selling', (route) =>
      route.fulfill({ status: 200, contentType: 'application/json', body: '[]' })
    );
    await page.setViewportSize({ width: size.w, height: size.h });
    await page.goto('/?s=test');

    await page.getByRole('link', { name: 'Selling' }).click();
    await page.getByText('No listings yet').waitFor({ timeout: 15000 });

    const { covered, coveredBy } = await coverage(page);
    expect(covered, `empty-state text covered by ${coveredBy}`).toBe(false);
  });
}
