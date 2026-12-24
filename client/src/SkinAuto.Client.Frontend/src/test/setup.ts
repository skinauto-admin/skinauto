import '@testing-library/jest-dom/vitest';
import { afterAll, afterEach, beforeAll } from 'vitest';
import '../i18n';
import { server } from './server';

// A request no handler answers fails the test that made it. msw's own 'error' only rejects the fetch, which a query
// swallows into its error state - so the test went on passing with half its data missing.
const unhandled: string[] = [];
beforeAll(() =>
  server.listen({
    onUnhandledFrame: ({ frame, defaults }) => {
      const { request } = frame.data as { request: Request };
      unhandled.push(`${request.method} ${new URL(request.url).pathname}`);
      defaults.error();
    }
  })
);
afterEach(() => {
  server.resetHandlers();
  const missed = unhandled.splice(0);
  if (missed.length > 0) {
    throw new Error(`Requests with no msw handler: ${[...new Set(missed)].join(', ')}`);
  }
});
afterAll(() => server.close());

Object.defineProperty(HTMLElement.prototype, 'getBoundingClientRect', {
  configurable: true,
  value() {
    return { width: 800, height: 600, top: 0, left: 0, right: 800, bottom: 600, x: 0, y: 0, toJSON() {} };
  }
});

class ResizeObserverStub {
  constructor(private readonly callback: ResizeObserverCallback) {}
  observe(target: Element) {
    this.callback(
      [
        {
          target,
          contentRect: { width: 800, height: 600 },
          borderBoxSize: [{ inlineSize: 800, blockSize: 600 }]
        } as unknown as ResizeObserverEntry
      ],
      this as unknown as ResizeObserver
    );
  }
  unobserve() {}
  disconnect() {}
}
globalThis.ResizeObserver = ResizeObserverStub as unknown as typeof ResizeObserver;

Object.defineProperty(window, 'matchMedia', {
  writable: true,
  configurable: true,
  value: (query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addEventListener() {},
    removeEventListener() {},
    addListener() {},
    removeListener() {},
    dispatchEvent: () => false
  })
});
