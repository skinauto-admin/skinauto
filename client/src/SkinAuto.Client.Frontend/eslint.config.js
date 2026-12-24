import js from '@eslint/js';
import stylistic from '@stylistic/eslint-plugin';
import reactHooks from 'eslint-plugin-react-hooks';
import reactRefresh from 'eslint-plugin-react-refresh';
import globals from 'globals';
import tseslint from 'typescript-eslint';

// The packaged app serves this UI on a new localhost port every launch, and the webview keys browser storage by origin,
// so anything kept there is gone by the next start. State that must survive belongs in the app (its settings and database,
// behind the local API); state that need not survive belongs in memory.
const forgottenEveryLaunch =
  'Browser storage is wiped on every launch of the packaged app (new port = new origin). Save it through the local API instead.';
const browserStorage = ['localStorage', 'sessionStorage', 'indexedDB'];

export default tseslint.config(
  { ignores: ['dist', 'coverage', 'playwright-report', 'test-results', 'src/api/generated'] },
  {
    extends: [js.configs.recommended, ...tseslint.configs.recommended],
    files: ['**/*.{ts,tsx}'],
    languageOptions: {
      ecmaVersion: 2022,
      globals: globals.browser
    },
    plugins: {
      '@stylistic': stylistic,
      'react-hooks': reactHooks,
      'react-refresh': reactRefresh
    },
    rules: {
      ...reactHooks.configs.recommended.rules,
      'react-hooks/exhaustive-deps': 'error',
      'react-hooks/set-state-in-effect': 'error',
      'react-hooks/incompatible-library': 'error',
      'react-refresh/only-export-components': ['error', { allowConstantExport: true }],
      '@stylistic/quotes': ['error', 'single', { avoidEscape: true, allowTemplateLiterals: 'always' }],
      '@stylistic/jsx-quotes': ['error', 'prefer-double'],
      '@stylistic/eol-last': ['error', 'always'],
      'no-restricted-globals': ['error', ...browserStorage.map((name) => ({ name, message: forgottenEveryLaunch }))],
      'no-restricted-properties': [
        'error',
        ...browserStorage.map((property) => ({ object: 'window', property, message: forgottenEveryLaunch })),
        { object: 'document', property: 'cookie', message: forgottenEveryLaunch }
      ]
    }
  },
  {
    files: ['**/*.test.{ts,tsx}', 'src/test/**'],
    languageOptions: {
      globals: { ...globals.browser, ...globals.node }
    }
  }
);
