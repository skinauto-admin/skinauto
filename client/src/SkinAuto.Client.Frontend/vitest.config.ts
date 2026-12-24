import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';
import { fileURLToPath } from 'node:url';

export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: [
      {
        find: /^.*\.(png|jpe?g|gif|svg|webp|css)$/,
        replacement: fileURLToPath(new URL('./src/test/asset-stub.ts', import.meta.url))
      }
    ]
  },
  test: {
    environment: './src/test/jsdomWithNodeFetch.ts',
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    coverage: {
      provider: 'v8',
      reporter: ['text-summary', 'html'],
      include: ['src/**/*.{ts,tsx}'],
      exclude: [
        'src/**/*.test.{ts,tsx}',
        'src/test/**',
        'src/main.tsx',
        'src/env.d.ts',
        'src/i18n.ts',
        'src/components/icons.tsx',
        // Generated from openapi.json; its behaviour is the fetcher's, which is covered.
        'src/api/generated/**'
      ],
      // Primary gate is statements/lines/branches ≥80 (mirrors the backend coverage gates). Functions is held
      // lower: React's pervasive inline callbacks (map renderers, Field render-props, mutation lifecycle handlers)
      // make the per-function metric systematically under-count, and forcing 80 there buys only low-value
      // exhaustive-interaction tests. Lines/branches at 90/80 already prove the code is exercised.
      thresholds: { lines: 80, branches: 80, statements: 80, functions: 70 }
    }
  }
});
