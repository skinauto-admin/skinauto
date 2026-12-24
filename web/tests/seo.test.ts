import { describe, expect, it } from 'vitest';
import { buildMeta, faqJsonLd, softwareJsonLd } from '../src/lib/seo';
import { repoUrl } from '../src/config';

describe('buildMeta', () => {
  it('builds an absolute canonical and a base-aware OG image from the site origin', () => {
    const meta = buildMeta('Documentation', '/skinauto/docs/');
    expect(meta.canonical).toBe('https://skinauto-admin.github.io/skinauto/docs/');
    expect(meta.ogImage).toBe('https://skinauto-admin.github.io/skinauto/og.png');
  });

  it('appends the site name to page titles but not to one that already carries it', () => {
    expect(buildMeta('FAQ', '/faq').fullTitle).toBe('FAQ · SkinAuto');
    expect(buildMeta('SkinAuto — CS2 Trading Bot', '/', false).fullTitle).toBe('SkinAuto — CS2 Trading Bot');
  });
});

describe('faqJsonLd', () => {
  it('produces schema.org FAQPage structured data', () => {
    const jsonLd = faqJsonLd([{ question: 'Is it safe?', answer: 'Yes.' }]);
    expect(jsonLd['@type']).toBe('FAQPage');
    expect(jsonLd.mainEntity).toEqual([
      { '@type': 'Question', name: 'Is it safe?', acceptedAnswer: { '@type': 'Answer', text: 'Yes.' } },
    ]);
  });
});

describe('softwareJsonLd', () => {
  it('publishes the app as free Windows software with no offer', () => {
    const jsonLd = softwareJsonLd('A bot.');
    expect(jsonLd['@type']).toBe('SoftwareApplication');
    expect(jsonLd.operatingSystem).toContain('Windows');
    expect(jsonLd).toMatchObject({ isAccessibleForFree: true, codeRepository: repoUrl, url: 'https://skinauto-admin.github.io/skinauto/' });
    expect(jsonLd).not.toHaveProperty('offers');
  });
});
