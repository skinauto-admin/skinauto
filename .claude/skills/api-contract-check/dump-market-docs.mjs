// Dumps every market.csgo.com API method's rendered documentation to <out>/<method>.txt.
// The index only lists methods; each method's text is rendered by the SPA after its nav link is clicked, so a plain
// fetch or `chrome --dump-dom` sees nothing but the index.
// Usage: node dump-market-docs.mjs <output-folder-outside-the-repo>
import { createRequire } from 'node:module';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const out = process.argv[2];
if (!out) {
  console.error('usage: node dump-market-docs.mjs <output-folder>');
  process.exit(2);
}

const here = dirname(fileURLToPath(import.meta.url));
// Reuses the frontend's playwright-core so the skill installs nothing; system Chrome avoids a browser download.
const require = createRequire(resolve(here, '../../../client/src/SkinAuto.Client.Frontend/package.json'));
const { chromium } = require('playwright-core');
const chrome = process.env.CHROME_PATH ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe';
const index = 'https://market.csgo.com/en/api';

mkdirSync(out, { recursive: true });
const browser = await chromium.launch({ executablePath: chrome });
const page = await browser.newPage();
await page.goto(index, { waitUntil: 'networkidle' });
const methods = [
  ...new Set(await page.$$eval('a[data-method]', (as) => as.map((a) => a.getAttribute('data-method')).filter(Boolean))),
];

const readMethod = (method) =>
  page.evaluate((id) => document.querySelector(`div.child[id="${CSS.escape(id)}"]`)?.innerText ?? null, method);

const captured = [];
const missing = [];
for (const method of methods) {
  // A section page holds several methods, so only navigate when this one is not already rendered.
  let text = await readMethod(method);
  if (text === null) {
    await page.goto(index, { waitUntil: 'networkidle' });
    await page.locator(`a[data-method="${method}"]`).first().click();
    await page
      .waitForSelector(`div.child[id="${method}"]`, { timeout: 10_000 })
      .catch(() => page.waitForTimeout(2_000));
    // Overview pages (prices, currencies, changelog...) are not div.child blocks; keep their whole content instead.
    text = (await readMethod(method)) ?? (await page.evaluate(() => document.querySelector('main')?.innerText ?? document.body.innerText));
  }

  if (!text?.trim()) {
    missing.push(method);
    continue;
  }

  writeFileSync(join(out, `${method.replace(/[^\w.-]/g, '_')}.txt`), text);
  captured.push(method);
}

await browser.close();
writeFileSync(join(out, 'index.txt'), `${captured.join('\n')}\n`);
console.log(`captured ${captured.length} methods into ${out}${missing.length ? `; empty: ${missing.join(', ')}` : ''}`);
