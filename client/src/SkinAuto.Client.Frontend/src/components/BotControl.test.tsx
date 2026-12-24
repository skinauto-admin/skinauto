import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import { BotControl } from './BotControl';
import { botStatus, operator, settings } from '../test/fixtures';
import { capture, fail, respond } from '../test/http';

afterEach(cleanup);

const venue = operator({ balance: 10 });

const idle = botStatus({ dryRun: true });

function renderControl() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <BotControl />
    </QueryClientProvider>
  );
}

describe('BotControl', () => {
  it('shows compact rail controls on small screens', async () => {
    const original = window.matchMedia;
    window.matchMedia = ((query: string) => ({
      matches: true,
      media: query,
      onchange: null,
      addEventListener() {},
      removeEventListener() {},
      addListener() {},
      removeListener() {},
      dispatchEvent: () => false
    })) as unknown as typeof window.matchMedia;
    try {
      respond('/api/bot/status', { ...idle });
      respond('/api/settings', settings({ steamConnected: true }));
      const startBuying = capture('/api/bot/buying/start', 'post', { ...idle, buying: true });

      renderControl();

      await userEvent.click(await screen.findByRole('button', { name: 'Start Buying' }));
      await waitFor(() => expect(startBuying).toHaveLength(1));
      expect(screen.queryByText('Bot controls')).not.toBeInTheDocument();
    } finally {
      window.matchMedia = original;
    }
  });

  it('starts buying and selling independently', async () => {
    respond('/api/bot/status', { ...idle });
    respond('/api/settings', settings({ steamConnected: true }));
    const startBuying = capture('/api/bot/buying/start', 'post', { ...idle, buying: true });
    const startSelling = capture('/api/bot/selling/start', 'post', { ...idle, selling: true });

    renderControl();

    await userEvent.click(await screen.findByRole('button', { name: 'Start Buying' }));
    await waitFor(() => expect(startBuying).toHaveLength(1));
    expect(startSelling).toHaveLength(0);

    await userEvent.click(screen.getByRole('button', { name: 'Start Selling' }));
    await waitFor(() => expect(startSelling).toHaveLength(1));
  });

  it('stops a section that is running', async () => {
    respond('/api/bot/status', { ...idle, buying: true });
    respond('/api/settings', settings({ steamConnected: true }));
    const stopBuying = capture('/api/bot/buying/stop', 'post', { ...idle });

    renderControl();

    await userEvent.click(await screen.findByRole('button', { name: 'Stop Buying' }));

    await waitFor(() => expect(stopBuying).toHaveLength(1));
  });

  it('surfaces a start error', async () => {
    respond('/api/bot/status', { ...idle });
    respond('/api/settings', settings({ steamConnected: true }));
    fail('/api/bot/buying/start', 'nope', 500, 'post');

    renderControl();

    await userEvent.click(await screen.findByRole('button', { name: 'Start Buying' }));

    expect(await screen.findByText('nope')).toBeInTheDocument();
  });

  it('blocks starting until Steam is connected', async () => {
    respond('/api/bot/status', { ...idle });
    respond('/api/settings', settings({ steamConnected: false }));
    const startBuying = capture('/api/bot/buying/start', 'post', { ...idle, buying: true });

    renderControl();

    const start = (await screen.findByRole('button', { name: 'Start Buying' })) as HTMLButtonElement;
    expect(start.disabled).toBe(true);
    expect(screen.getByText('Connect Steam')).toBeInTheDocument();

    await userEvent.click(start);
    expect(startBuying).toHaveLength(0);
  });

  // A venue is never a reason not to start: the engine skips what is not ready and says so in the sidebar.
  it('starts on Steam alone with no venue ready', async () => {
    respond('/api/bot/status', { ...idle });
    respond('/api/settings', settings({ steamConnected: true }));
    respond('/api/operators', [{ ...venue, status: 'not_set_up' }]);
    const startBuying = capture('/api/bot/buying/start', 'post', { ...idle, buying: true });

    renderControl();

    await userEvent.click(await screen.findByRole('button', { name: 'Start Buying' }));

    await waitFor(() => expect(startBuying).toHaveLength(1));
    // A market is optional, so its absence is not reported as a missing step.
    expect(screen.queryByText(/Operators/)).not.toBeInTheDocument();
  });

  it('counts the venues that are ready', async () => {
    respond('/api/bot/status', { ...idle });
    respond('/api/settings', settings({ steamConnected: true }));
    respond('/api/operators', [venue]);

    renderControl();

    expect(await screen.findByText('Operators · 1 ready')).toBeInTheDocument();
  });

  it('surfaces a stop error', async () => {
    respond('/api/bot/status', { ...idle, buying: true });
    respond('/api/settings', settings({ steamConnected: true }));
    fail('/api/bot/buying/stop', 'stop failed', 500, 'post');

    renderControl();

    await userEvent.click(await screen.findByRole('button', { name: 'Stop Buying' }));

    expect(await screen.findByText('stop failed')).toBeInTheDocument();
  });

  it('surfaces errors in the compact rail', async () => {
    const original = window.matchMedia;
    window.matchMedia = ((query: string) => ({
      matches: true,
      media: query,
      onchange: null,
      addEventListener() {},
      removeEventListener() {},
      addListener() {},
      removeListener() {},
      dispatchEvent: () => false
    })) as unknown as typeof window.matchMedia;
    try {
      respond('/api/bot/status', { ...idle });
      respond('/api/settings', settings({ steamConnected: true }));
      fail('/api/bot/buying/start', 'rail nope', 500, 'post');

      renderControl();

      await userEvent.click(await screen.findByRole('button', { name: 'Start Buying' }));

      expect(await screen.findByText('rail nope')).toBeInTheDocument();
    } finally {
      window.matchMedia = original;
    }
  });
});
