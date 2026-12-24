import { siteUrl, siteName, repoUrl, withBase } from '../config';

export interface Meta {
  fullTitle: string;
  canonical: string;
  ogImage: string;
}

// `pathname` is the request path, which already carries the base; the OG image is a public asset, so it needs it added.
export function buildMeta(title: string, pathname: string, branded = true): Meta {
  return {
    fullTitle: branded ? `${title} · ${siteName}` : title,
    canonical: new URL(pathname, siteUrl).href,
    ogImage: new URL(withBase('/og.png'), siteUrl).href,
  };
}

export interface FaqItem {
  question: string;
  answer: string;
}

export function faqJsonLd(items: FaqItem[]) {
  return {
    '@context': 'https://schema.org',
    '@type': 'FAQPage',
    mainEntity: items.map((item) => ({
      '@type': 'Question',
      name: item.question,
      acceptedAnswer: { '@type': 'Answer', text: item.answer },
    })),
  };
}

export function softwareJsonLd(description: string) {
  return {
    '@context': 'https://schema.org',
    '@type': 'SoftwareApplication',
    name: siteName,
    applicationCategory: 'FinanceApplication',
    operatingSystem: 'Windows 10, Windows 11',
    url: new URL(withBase('/'), siteUrl).href,
    description,
    isAccessibleForFree: true,
    license: 'https://opensource.org/licenses/MIT',
    codeRepository: repoUrl,
  };
}
