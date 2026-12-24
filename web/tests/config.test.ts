import { describe, expect, it } from 'vitest';
import { siteUrl, nav, repoUrl, releasesUrl, issuesUrl, withBase, rebaseHtml } from '../src/config';

describe('config', () => {
  it('falls back to the GitHub Pages origin and project sub-path when no env is set', () => {
    expect(siteUrl).toBe('https://skinauto-admin.github.io');
    expect(withBase('/docs/')).toBe('/skinauto/docs/');
    expect(withBase('/')).toBe('/skinauto/');
  });

  it('points downloads and support at the GitHub repository', () => {
    expect(repoUrl).toBe('https://github.com/skinauto-admin/skinauto');
    expect(releasesUrl).toBe(`${repoUrl}/releases/latest`);
    expect(issuesUrl).toBe(`${repoUrl}/issues`);
  });

  it('prefixes site-absolute markdown links and images with the base, leaving external and protocol-relative ones', () => {
    expect(rebaseHtml('<a href="/docs/x/">x</a><img src="/screenshots/a.png"><a href="https://a.b/">e</a><a href="//cdn/x">c</a>')).toBe(
      '<a href="/skinauto/docs/x/">x</a><img src="/skinauto/screenshots/a.png"><a href="https://a.b/">e</a><a href="//cdn/x">c</a>',
    );
  });

  it('exposes docs and faq in the nav', () => {
    expect(nav.map((item) => item.href)).toEqual(['/docs/', '/faq/']);
  });
});
