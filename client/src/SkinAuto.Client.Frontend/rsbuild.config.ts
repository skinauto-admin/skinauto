import { defineConfig } from '@rsbuild/core';
import { pluginReact } from '@rsbuild/plugin-react';

export default defineConfig({
  plugins: [pluginReact()],
  html: {
    title: 'SkinAuto',
    favicon: './src/assets/icon.png'
  },
  server: {
    port: 3000,
    proxy: {
      '/api': 'http://127.0.0.1:5179',
      '/hub': { target: 'http://127.0.0.1:5179', ws: true }
    }
  },
  source: {
    entry: {
      index: './src/main.tsx'
    }
  },
  output: {
    distPath: {
      root: 'dist'
    }
  }
});
