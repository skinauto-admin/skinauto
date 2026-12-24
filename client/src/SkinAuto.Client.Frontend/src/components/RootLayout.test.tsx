import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';

vi.mock('@tanstack/react-router', () => ({
  Link: (props: { children?: unknown }) => <a>{props.children as never}</a>,
  Outlet: () => <section aria-label="routed page" />,
  useNavigate: () => vi.fn()
}));

import { botStatus, profile, settings } from '../test/fixtures';
import { fail, respond } from '../test/http';
import { server } from '../test/server';
import { useUpdateApply } from '../updateApply';
import { RootLayout } from './RootLayout';

afterEach(() => {
  cleanup();
  useUpdateApply.setState({ applying: false });
});

function mockShell() {
  respond('/api/bot/status', botStatus());
  respond('/api/settings', settings());
  respond('/api/bot/purchases', []);
  respond('/api/profiles', [profile({ id: 'p1', createdAt: '2026-01-01T00:00:00Z' })]);
}

function renderLayout() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <RootLayout />
    </QueryClientProvider>
  );
}

describe('RootLayout', () => {
  it('opens straight into the app shell, with no sign-in', async () => {
    mockShell();
    renderLayout();

    expect(await screen.findByRole('region', { name: 'routed page' })).toBeInTheDocument();
  });

  it('shows the service error when the local service does not answer', async () => {
    fail('/api/profiles', 'down');
    renderLayout();

    expect(await screen.findByText("Can't reach the local service")).toBeInTheDocument();
  });

  it('retries after a service error', async () => {
    let calls = 0;
    mockShell();
    server.use(
      http.get('/api/profiles', () =>
        calls++ === 0
          ? HttpResponse.json({ title: 'Error', detail: 'down' }, { status: 500 })
          : HttpResponse.json([profile({ id: 'p1', createdAt: '2026-01-01T00:00:00Z' })])
      )
    );
    renderLayout();

    await screen.findByText("Can't reach the local service");
    await userEvent.click(screen.getByRole('button', { name: 'Retry' }));

    expect(await screen.findByRole('region', { name: 'routed page' })).toBeInTheDocument();
    expect(calls).toBeGreaterThanOrEqual(2);
  });

  it('shows the update banner when a newer release is staged', async () => {
    mockShell();
    respond('/api/update', { current: '1.0.0', version: '3.1.0', notes: null });
    renderLayout();

    expect(await screen.findByText(/3\.1\.0 is available/i)).toBeInTheDocument();
  });

  it('shows the restart screen while an update restarts the app', async () => {
    fail('/api/update/apply', 'connection closed', 500, 'post');
    mockShell();
    useUpdateApply.getState().apply();
    renderLayout();

    expect(await screen.findByText('Restarting to finish the update…')).toBeInTheDocument();
  });
});
