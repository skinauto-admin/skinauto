import { afterEach, describe, it, expect } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { ActivityLog } from './ActivityLog';
import type { PurchaseLogResponse, SettingsResponse } from '../api/generated/model';
import { settings as settingsFixture } from '../test/fixtures';
import { capture, respond } from '../test/http';

const settings = (activityCollapsed: boolean, keepRunningOnClose = true): SettingsResponse =>
  settingsFixture({ activityCollapsed, keepRunningOnClose, steamConnected: false });

afterEach(cleanup);

function renderActivity(entries: PurchaseLogResponse[] = []) {
  respond('/api/bot/purchases', entries);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <ActivityLog />
    </QueryClientProvider>
  );
}

describe('ActivityLog collapse persistence', () => {
  it('seeds expanded from settings', async () => {
    respond('/api/settings', settings(false));
    renderActivity();
    await waitFor(() => expect(screen.getByRole('button').getAttribute('aria-expanded')).toBe('true'));
  });

  it('seeds collapsed from settings', async () => {
    respond('/api/settings', settings(true));
    renderActivity();
    await waitFor(() => expect(screen.getByRole('button').getAttribute('aria-expanded')).toBe('false'));
  });

  // The settings PUT replaces the whole object, so a field this body forgets reverts to the host's default
  // (KeepRunningOnClose defaults to true) — collapsing the log used to silently switch it back on.
  it('leaves the close-behaviour setting exactly as the user chose it', async () => {
    respond('/api/settings', settings(false, false));
    const saved = capture('/api/settings', 'put', settings(true, false));
    renderActivity();
    await waitFor(() => expect(screen.getByRole('button').getAttribute('aria-expanded')).toBe('true'));

    await userEvent.click(screen.getByRole('button'));

    await waitFor(() => expect(saved).toEqual([expect.objectContaining({ keepRunningOnClose: false })]));
  });

  it('persists the new state to settings when toggled', async () => {
    respond('/api/settings', settings(false));
    const saved = capture('/api/settings', 'put', settings(true));
    renderActivity();
    await waitFor(() => expect(screen.getByRole('button').getAttribute('aria-expanded')).toBe('true'));

    await userEvent.click(screen.getByRole('button'));

    expect(screen.getByRole('button').getAttribute('aria-expanded')).toBe('false');
    await waitFor(() => expect(saved).toEqual([expect.objectContaining({ activityCollapsed: true })]));
  });
});

describe('ActivityLog rows', () => {
  it('shows a buy that failed in flight as still being checked, not as bought or failed', async () => {
    respond('/api/settings', settings(false));
    renderActivity([
      {
        id: '1',
        operator: 'tm',
        group: null,
        imageUrl: null,
        marketHashName: 'AK-47 | Redline (Field-Tested)',
        price: 50,
        currency: 'USD',
        count: null,
        status: 'unconfirmed',
        stage: null,
        timestamp: new Date().toISOString()
      }
    ]);

    expect(await screen.findByText('Checking with market')).toBeInTheDocument();
    expect(screen.queryByText('Purchased')).not.toBeInTheDocument();
    expect(screen.queryByText('Failed')).not.toBeInTheDocument();
  });
});
