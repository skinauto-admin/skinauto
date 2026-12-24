import { describe, expect, it } from 'vitest';
import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

function frontmatter(path: string): Record<string, string> {
  const match = readFileSync(path, 'utf8').match(/^---\r?\n([\s\S]*?)\r?\n---/);
  const fm: Record<string, string> = {};
  for (const line of match?.[1].split('\n') ?? []) {
    const idx = line.indexOf(':');
    if (idx > 0) fm[line.slice(0, idx).trim()] = line.slice(idx + 1).trim();
  }
  return fm;
}

const docsDir = fileURLToPath(new URL('../src/content/docs', import.meta.url));
const faqDir = fileURLToPath(new URL('../src/content/faq', import.meta.url));
const mdFiles = (dir: string) => readdirSync(dir).filter((f) => f.endsWith('.md'));

describe('docs content', () => {
  const files = mdFiles(docsDir);

  it('ships a first set of guides', () => {
    expect(files.length).toBeGreaterThanOrEqual(5);
  });

  it.each(files)('%s has title, description and order', (file) => {
    const fm = frontmatter(`${docsDir}/${file}`);
    expect(fm.title).toBeTruthy();
    expect(fm.description).toBeTruthy();
    expect(fm.order).toBeTruthy();
  });
});

// A guide image without a size makes the page jump as it loads (a layout shift search engines score), so screenshots
// are written as <img> with their real dimensions - and a re-captured screenshot must not leave a stale size behind.
describe('docs images', () => {
  const publicDir = fileURLToPath(new URL('../public', import.meta.url));

  it('gives every screenshot its real width and height', () => {
    const images = mdFiles(docsDir).flatMap((file) => {
      const body = readFileSync(`${docsDir}/${file}`, 'utf8');
      expect(body).not.toMatch(/!\[[^\]]*\]\(\/screenshots\//);
      return [...body.matchAll(/<img src="([^"]+)"[^>]*width="(\d+)" height="(\d+)"/g)];
    });

    const wrong = images
      .map(([, src, width, height]) => {
        const png = readFileSync(`${publicDir}${src}`);
        return { src, declared: `${width}x${height}`, actual: `${png.readUInt32BE(16)}x${png.readUInt32BE(20)}` };
      })
      .filter((image) => image.declared !== image.actual);

    expect(images.length).toBeGreaterThan(0);
    expect(wrong).toEqual([]);
  });
});

describe('faq content', () => {
  const files = mdFiles(faqDir);

  it('ships a first set of questions', () => {
    expect(files.length).toBeGreaterThanOrEqual(5);
  });

  it.each(files)('%s has question and order', (file) => {
    const fm = frontmatter(`${faqDir}/${file}`);
    expect(fm.question).toBeTruthy();
    expect(fm.order).toBeTruthy();
  });
});
