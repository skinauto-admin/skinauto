import type { APIContext } from 'astro';
import { describe, expect, it } from 'vitest';
import { GET } from '../src/pages/robots.txt';

describe('robots.txt', () => {
  it('lets every crawler in and points it at the sitemap under the base path', async () => {
    const response = (await GET({} as APIContext)) as Response;

    expect(response.headers.get('Content-Type')).toBe('text/plain');
    expect(await response.text()).toBe('User-agent: *\nAllow: /\n\nSitemap: https://skinauto-admin.github.io/skinauto/sitemap-index.xml\n');
  });
});
