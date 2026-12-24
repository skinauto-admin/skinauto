// The deployed origin and sub-path come from astro.config.mjs (SITE_URL / BASE_PATH envs), so nothing here hardcodes them.
export const siteUrl = import.meta.env.SITE ?? 'https://skinauto-admin.github.io';
const basePrefix = import.meta.env.BASE_URL.replace(/\/$/, '');

// Every same-site link and asset goes through this, because GitHub Pages serves the site under /<repo>/.
export const withBase = (path: string) => `${basePrefix}${path}`;

export const siteName = 'SkinAuto';

export const repoUrl = 'https://github.com/skinauto-admin/skinauto';
export const releasesUrl = `${repoUrl}/releases/latest`;
export const issuesUrl = `${repoUrl}/issues`;

export const nav = [
  { href: '/docs/', label: 'Docs' },
  { href: '/faq/', label: 'FAQ' },
];

// Markdown content writes site-absolute paths (/docs/x/, /screenshots/...) so it reads the same wherever it's deployed;
// this prefixes them with the base on render.
export const rebaseHtml = (html: string) => html.replace(/(\s(?:href|src))="\/(?!\/)/g, `$1="${withBase('/')}`);
