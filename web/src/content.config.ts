import { defineCollection, z } from 'astro:content';
import { glob } from 'astro/loaders';

// Docs = non-technical, user-facing configuration & how-to guides. No product internals.
const docs = defineCollection({
  loader: glob({ pattern: '**/*.md', base: './src/content/docs' }),
  schema: z.object({
    title: z.string(),
    // Search engines cut descriptions past ~160 characters, and Bing flags the page.
    description: z.string().max(160),
    order: z.number().default(99),
  }),
});

const faq = defineCollection({
  loader: glob({ pattern: '**/*.md', base: './src/content/faq' }),
  schema: z.object({
    question: z.string(),
    order: z.number().default(99),
  }),
});

export const collections = { docs, faq };
