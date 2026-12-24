import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { RouterProvider } from '@tanstack/react-router';
import { act, cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import i18n from './i18n';
import { router } from './router';
import { respond } from './test/http';
import { botStatus, operator, profile, settings, steamStatus } from './test/fixtures';

const t = (key: string) => i18n.t(key);

// The real route tree, hash history and RootLayout - nothing about @tanstack/react-router is mocked.
async function renderApp(path = '/') {
  await act(() => router.navigate({ to: path }));
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  );
}

beforeEach(() => {
  respond('/api/settings', settings({ onboardingDismissed: true }));
  respond('/api/operators', [operator()]);
  respond('/api/operators/steam', { operator: operator({ id: 'steam' }), termsAcceptedAt: null });
  respond('/api/bot/status', botStatus());
  respond('/api/bot/purchases', []);
  respond('/api/profiles', [profile()]);
  respond('/api/buying/market', {});
  respond('/api/selling/market', {});
  respond('/api/steam/status', steamStatus());
  respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
});

afterEach(() => {
  cleanup();
});

describe('router', () => {
  it('opens on Buying and moves between sections from the sidebar', async () => {
    await renderApp();
    expect(await screen.findByRole('heading', { level: 1, name: t('buying.title') })).toBeInTheDocument();

    await userEvent.click(screen.getByRole('link', { name: t('nav.selling') }));

    expect(await screen.findByRole('heading', { level: 1, name: t('selling.title') })).toBeInTheDocument();
    expect(window.location.hash).toBe('#/selling');
  });

  it('lands on a deep link directly', async () => {
    await renderApp('/settings');

    expect(await screen.findByRole('heading', { level: 1, name: t('settings.title') })).toBeInTheDocument();
  });

  it('reaches every section', async () => {
    await renderApp();
    await screen.findByRole('heading', { level: 1, name: t('buying.title') });

    for (const [nav, title] of [
      ['nav.operators', 'operators.title'],
      ['nav.steam', 'steam.title'],
      ['nav.settings', 'settings.title'],
      ['nav.buying', 'buying.title']
    ]) {
      await userEvent.click(screen.getByRole('link', { name: t(nav) }));
      expect(await screen.findByRole('heading', { level: 1, name: t(title) })).toBeInTheDocument();
    }
  });
});
