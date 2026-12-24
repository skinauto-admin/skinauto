import { defineConfig } from 'orval';

// GET /api/profiles/{id}/buying/start -> postProfilesIdBuyingStart: the spec has no operation ids, and the route is
// the one name every endpoint already has.
const operationName = (_: unknown, route: string, verb: string) =>
  verb +
  route
    .replace(/^\/api/, '')
    .split(/[/-]/)
    .filter(Boolean)
    .map((part) => part.replace(/[${}]/g, '').replace(/:.*$/, ''))
    .map((part) => part[0].toUpperCase() + part.slice(1))
    .join('');

export default defineConfig({
  api: {
    input: './openapi.json',
    output: {
      mode: 'tags-split',
      target: 'src/api/generated',
      schemas: 'src/api/generated/model',
      client: 'react-query',
      httpClient: 'fetch',
      clean: true,
      override: {
        operationName,
        mutator: { path: 'src/api/fetcher.ts', name: 'apiFetch' },
        fetch: { includeHttpResponseReturnType: false }
      }
    }
  }
});
