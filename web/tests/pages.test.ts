import { existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { experimental_AstroContainer as AstroContainer } from 'astro/container';
import type { AstroComponentFactory } from 'astro/runtime/server/index.js';
import { getCollection } from 'astro:content';
import { parse, type HTMLElement } from 'node-html-parser';
import { beforeAll, describe, expect, it } from 'vitest';
import { issuesUrl, releasesUrl, repoUrl, withBase } from '../src/config';
import Home from '../src/pages/index.astro';
import DocsIndex from '../src/pages/docs/index.astro';
import * as DocPage from '../src/pages/docs/[...slug].astro';
import Faq from '../src/pages/faq.astro';
import NotFound from '../src/pages/404.astro';

let container: AstroContainer;

beforeAll(async () => {
  container = await AstroContainer.create();
});

async function render(page: AstroComponentFactory, options?: Parameters<AstroContainer['renderToString']>[1]) {
  return parse(await container.renderToString(page, options));
}

const linksNamed = (page: HTMLElement, text: string) =>
  page.querySelectorAll('a').filter((link) => link.text.trim() === text);

const hrefOf = (page: HTMLElement, text: string) => linksNamed(page, text).map((link) => link.getAttribute('href'));

async function docEntries() {
  const entries = (await getCollection('docs')).sort((a, b) => a.data.order - b.data.order);
  expect(entries.length).toBeGreaterThanOrEqual(5);
  return entries;
}

describe('every page', () => {
  it.each([
    ['home', Home],
    ['docs', DocsIndex],
    ['faq', Faq],
    ['404', NotFound],
  ])('keeps the %s description within the 160 characters search engines show', async (_, component) => {
    const page = await render(component);

    const description = page.querySelector('meta[name="description"]')?.getAttribute('content') ?? '';
    expect(description.length).toBeGreaterThan(0);
    expect(description.length).toBeLessThanOrEqual(160);
  });
});

describe('home page', () => {
  it('is the docs index', async () => {
    const page = await render(Home);

    expect(page.querySelector('h1')?.text).toBe('Documentation');
    expect(page.querySelector('script[type="application/ld+json"]')?.text).toContain('SoftwareApplication');
  });

  it('carries the header and footer: docs, FAQ, GitHub, download, licence and disclaimer', async () => {
    const page = await render(Home);

    expect(hrefOf(page, 'Docs')).toEqual([withBase('/docs/')]);
    expect(hrefOf(page, 'FAQ')).toEqual([withBase('/faq/')]);
    expect(hrefOf(page, 'GitHub')).toEqual([repoUrl]);
    expect(hrefOf(page, 'Download')).toEqual([releasesUrl]);
    expect(page.querySelector('footer')?.text).toContain('MIT licensed');
    expect(page.querySelector('footer')?.text).toContain('Unofficial, not affiliated with Valve or market.csgo.com. Use at your own risk.');
  });
});

describe('docs', () => {
  it('lists every guide in its configured order', async () => {
    const page = await render(DocsIndex);
    const entries = await docEntries();

    const cards = page.querySelectorAll('main a').filter((link) => link.querySelector('h2'));
    expect(cards.map((card) => card.getAttribute('href'))).toEqual(entries.map((entry) => withBase(`/docs/${entry.id}/`)));
    expect(cards.map((card) => card.querySelector('h2')?.text)).toEqual(entries.map((entry) => entry.data.title));
  });

  it('builds one page per guide', async () => {
    const paths = await DocPage.getStaticPaths();
    const entries = await docEntries();

    expect(paths.map((path) => path.params.slug)).toEqual(entries.map((entry) => entry.id));
  });

  it('renders a guide with its title, its body and itself marked in the sidebar', async () => {
    const [first] = await DocPage.getStaticPaths();

    const page = await render(DocPage.default, { params: first.params, props: first.props });

    const current = page.querySelectorAll('aside a[aria-current="page"]');
    expect(current.map((link) => link.getAttribute('href'))).toEqual([withBase(`/docs/${first.params.slug}/`)]);
    expect(page.querySelector('title')?.text).toContain(first.props.entry.data.title);
    expect(page.querySelector('article')?.text.trim().length).toBeGreaterThan(200);
  });
});

describe('faq', () => {
  it('answers every question in the collection and points to GitHub Issues', async () => {
    const page = await render(Faq);
    const questions = (await getCollection('faq')).map((entry) => entry.data.question);
    expect(questions.length).toBeGreaterThanOrEqual(5);

    for (const question of questions) {
      expect(page.text).toContain(question);
    }
    expect(page.querySelectorAll('main a').some((link) => link.getAttribute('href') === issuesUrl)).toBe(true);
  });
});

describe('404', () => {
  it('offers a way home and to the docs', async () => {
    const page = await render(NotFound);

    expect(page.querySelector('h1')?.text).toBe('Page not found');
    expect(hrefOf(page, 'Back home')).toEqual([withBase('/')]);
    expect(hrefOf(page, 'Documentation')).toEqual([withBase('/docs/')]);
  });
});

// Astro builds a page per route but does not check the links between them, so a renamed guide leaves a dead link behind.
describe('internal links', () => {
  const publicDir = fileURLToPath(new URL('../public', import.meta.url));
  const base = withBase('');

  it('every same-site link on every page carries the base path and goes somewhere that exists', async () => {
    const entries = await docEntries();
    // The canonical, trailing-slash form only: the bare one costs a redirect hop.
    const routes = new Set(['/', '/docs/', '/faq/', ...entries.map((e) => `/docs/${e.id}/`)]);
    const docPages = await Promise.all(
      (await DocPage.getStaticPaths()).map((path) => render(DocPage.default, { params: path.params, props: path.props })),
    );
    const pages = [...(await Promise.all([Home, DocsIndex, Faq, NotFound].map((page) => render(page)))), ...docPages];

    const broken = pages
      .flatMap((page) => [
        ...page.querySelectorAll('a[href^="/"]').map((link) => link.getAttribute('href')!),
        ...page.querySelectorAll('img[src^="/"], link[href^="/"]').map((el) => el.getAttribute('src') ?? el.getAttribute('href')!),
      ])
      .map((href) => href.split('#')[0])
      .filter((href) => {
        if (!href.startsWith(`${base}/`)) return true;
        const path = href.slice(base.length);
        // The sitemap is generated by the integration at build time only.
        return path !== '/sitemap-index.xml' && !routes.has(path) && !existsSync(`${publicDir}${path}`);
      });

    expect([...new Set(broken)]).toEqual([]);
  });
});
