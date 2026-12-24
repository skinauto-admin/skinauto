import { builtinEnvironments, type Environment } from 'vitest/runtime';

// jsdom installs its own AbortController, and Node's fetch - the one msw intercepts - refuses a signal that is not its
// own ("Expected signal to be an instance of AbortSignal"), so every mocked request failed before reaching a handler.
// The DOM stays jsdom's; the network primitives stay Node's, as they are in the real app's browser.
const keep = ['fetch', 'Request', 'Response', 'Headers', 'FormData', 'AbortController', 'AbortSignal'] as const;

export default <Environment>{
  name: 'jsdom-with-node-fetch',
  viteEnvironment: 'client',
  async setup(global, options) {
    const node = Object.fromEntries(keep.map((key) => [key, globalThis[key]]));
    const jsdom = await builtinEnvironments.jsdom.setup(global, options);
    Object.assign(global, node);
    return jsdom;
  }
};
