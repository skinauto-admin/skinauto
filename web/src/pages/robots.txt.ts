import type { APIRoute } from 'astro';
import { siteUrl, withBase } from '../config';

// Generated (not a static file) so the Sitemap line follows the configured origin and base path.
export const GET: APIRoute = () => {
  const body = `User-agent: *\nAllow: /\n\nSitemap: ${new URL(withBase('/sitemap-index.xml'), siteUrl).href}\n`;
  return new Response(body, { headers: { 'Content-Type': 'text/plain' } });
};
