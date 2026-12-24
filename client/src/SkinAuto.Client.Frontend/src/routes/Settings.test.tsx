import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http } from 'msw';
import { afterEach, describe, expect, it } from 'vitest';
import type { SettingsResponse } from '../api/generated/model';
import { botStatus as botStatusFixture, settings, steamStatus } from '../test/fixtures';
import { capture, fail, respond } from '../test/http';
import { server } from '../test/server';
import { Settings } from './Settings';

afterEach(cleanup);

const baseSettings = settings({ steamConnected: false });

const botStatus = botStatusFixture({ dryRun: true });

function setup(overrides: Partial<SettingsResponse> = {}) {
  respond('/api/settings', { ...baseSettings, ...overrides });
  respond('/api/bot/status', botStatus);
  respond(
    '/api/steam/status',
    steamStatus({ linked: false, steamId: '1', profileName: null, backupsAcknowledged: false })
  );
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <Settings />
    </QueryClientProvider>
  );
}

describe('Settings', () => {
  it('opens a help page through the shell, which owns the address', async () => {
    const opened = capture('/api/help/open/faq', 'post');
    setup();

    await userEvent.click(await screen.findByRole('button', { name: 'FAQ' }));

    await waitFor(() => expect(opened).toHaveLength(1));
  });

  it('says so when the page cannot be opened, rather than looking like a dead link', async () => {
    fail('/api/help/open/docs', '503', 503, 'post');
    setup();

    await userEvent.click(await screen.findByRole('button', { name: 'Docs' }));

    expect(await screen.findByText(/Couldn’t open that page/)).toBeInTheDocument();
  });

  it('prints the version the sidebar shows, so a support conversation quotes one number', async () => {
    setup();

    expect(await screen.findByText('v1.0.0')).toBeInTheDocument();
  });

  // No Save button: a setting the user has just changed is one they have decided on.
  it('saves a changed setting by itself', async () => {
    const saves = capture('/api/settings', 'put', baseSettings);
    setup();

    await userEvent.click(await screen.findByRole('checkbox', { name: /Desktop notifications/ }));

    await waitFor(() => expect(saves).not.toHaveLength(0));
    expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument();
  });

  it('offers the close-behaviour toggle where a tray exists', async () => {
    setup({ traySupported: true });

    expect(await screen.findByText('Keep running after closing')).toBeInTheDocument();
  });

  // Linux and macOS have no tray to go to, so the toggle is hidden rather than shown disabled - there is nothing the
  // user could do about it, and a dead switch invites a support question.
  it('hides the close-behaviour toggle where there is no tray', async () => {
    setup({ traySupported: false });
    await screen.findByText('Application');

    expect(screen.queryByText('Keep running after closing')).not.toBeInTheDocument();
  });

  it('describes what turning the close-behaviour toggle off will do', async () => {
    setup({ traySupported: true, keepRunningOnClose: false });

    expect(await screen.findByText(/quits SkinAuto and stops the bot/i)).toBeInTheDocument();
  });

  // Nothing is written for a panel the user has only read.
  it('saves nothing until something changes', async () => {
    const saves = capture('/api/settings', 'put', baseSettings);
    setup();
    await screen.findByText('Application');

    expect(saves).toHaveLength(0);
  });

  // Every venue field moved to its own card, so nothing here may offer a second place to set them.
  it('no longer offers the market key, currency, feed or polling interval', async () => {
    setup();
    await screen.findByText('Application');

    expect(screen.queryByPlaceholderText(/Paste your market secret key/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/Account currency/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/Realtime monitoring/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/Polling interval/i)).not.toBeInTheDocument();
  });

  it('confirms then clears local data', async () => {
    let clears = 0;
    server.use(
      http.post('/api/local-data/clear', () => {
        clears++;
        return new Promise<Response>(() => {});
      })
    );
    setup();
    await screen.findByText('Danger zone');

    await userEvent.click(screen.getByRole('button', { name: /Clear all local data/i }));
    await userEvent.click(screen.getByRole('button', { name: 'Continue' }));
    await userEvent.click(screen.getByRole('button', { name: 'Delete everything permanently' }));

    await waitFor(() => expect(clears).toBe(1));
  });

  it('says why when clearing is refused because a bot is still trading', async () => {
    fail('/api/local-data/clear', "Stop every profile's bot before clearing local data.", 409, 'post');
    setup();
    await screen.findByText('Danger zone');

    await userEvent.click(screen.getByRole('button', { name: /Clear all local data/i }));
    await userEvent.click(screen.getByRole('button', { name: 'Continue' }));
    await userEvent.click(screen.getByRole('button', { name: 'Delete everything permanently' }));

    expect(await screen.findByText("Stop every profile's bot before clearing local data.")).toBeInTheDocument();
  });

  it('toggles dry run', async () => {
    const dryRuns = capture('/api/bot/dry-run', 'post', { ...botStatus, dryRun: false });
    setup();
    await screen.findByText('Dry run');

    const radios = screen.getAllByRole('radio');
    fireEvent.click(radios[radios.length - 1]);

    await waitFor(() => expect(dryRuns).toEqual([{ enabled: false }]));
  });
});
