/// <reference types="vitest/config" />
import { execFileSync } from 'node:child_process';
import { copyFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { getViteConfig } from 'astro/config';

// getCollection reads a content store that Vitest - Astro in dev mode - looks for in .astro/, where only `astro dev`
// writes it. A clean checkout (CI) has none, so every collection was empty; it passed locally only because a dev run
// had left one behind. `astro sync` builds the store in production's cache dir, so it is synced there and copied over
// before getViteConfig loads it.
const here = (path: string) => fileURLToPath(new URL(path, import.meta.url));
execFileSync(process.execPath, [here('./node_modules/astro/bin/astro.mjs'), 'sync'], { cwd: here('.'), stdio: 'ignore' });
copyFileSync(here('./node_modules/.astro/data-store.json'), here('./.astro/data-store.json'));

// Astro's own Vite pipeline, so tests can compile .astro files and render pages through the Container API.
export default getViteConfig({
  test: {
    environment: 'node',
    include: ['tests/**/*.test.ts'],
    // Vitest pins Vite's base to /, so the deployed sub-path is supplied here to keep base-aware links under test.
    env: { BASE_URL: '/skinauto' },
    coverage: {
      provider: 'v8',
      reporter: ['text-summary', 'html'],
      include: ['src/config.ts', 'src/lib/**/*.ts', 'src/pages/**/*.ts'],
      thresholds: { lines: 80, branches: 80, statements: 80, functions: 70 },
    },
  },
});
