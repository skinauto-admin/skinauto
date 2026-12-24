import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

vi.mock('@tanstack/react-router', () => ({
  Link: (props: { children?: unknown }) => <a href="#">{props.children as never}</a>,
  useNavigate: () => vi.fn()
}));

import type { TradeLogResponse } from '../api/generated/model';
import { botStatus, profile, settings, tradeLogEntry } from '../test/fixtures';
import { capture, respond } from '../test/http';
import { Sidebar } from './Sidebar';

afterEach(cleanup);

const held = (over: Partial<TradeLogResponse> = {}): TradeLogResponse =>
  tradeLogEntry({
    tradeOfferId: '1',
    headline: null,
    partner: null,
    direction: 'in',
    status: 'unmatched_held',
    resolution: null,
    updatedAt: '2026-01-01T00:00:00Z',
    ...over
  });

function renderSidebar(tradeLog: TradeLogResponse[] = []) {
  respond('/api/bot/status', botStatus());
  respond('/api/settings', settings());
  respond('/api/operators', []);
  const tradeLogReads = capture('/api/trade-log', 'get', tradeLog);
  respond('/api/profiles', [profile({ id: 'p1', createdAt: '2026-01-01T00:00:00Z' })]);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queryClient}>
      <Sidebar version="1.2.3.0" />
    </QueryClientProvider>
  );
  return tradeLogReads;
}

describe('Sidebar', () => {
  it('renders navigation and the trimmed version', () => {
    renderSidebar();

    expect(screen.getByRole('link', { name: 'Buying' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Selling' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Settings' })).toBeInTheDocument();
    expect(screen.getByText('v1.2.3')).toBeInTheDocument();
  });

  it('shows a review dot only when a confirmation needs manual approval', async () => {
    renderSidebar([held({ tradeOfferId: 'a' }), held({ tradeOfferId: 'b', status: 'confirmed' })]);

    expect(await screen.findByRole('status', { name: /1 trade/ })).toBeInTheDocument();
  });

  it('shows no review dot when nothing is held', async () => {
    const tradeLogReads = renderSidebar([held({ status: 'confirmed', resolution: 'auto' })]);

    await waitFor(() => expect(tradeLogReads).not.toHaveLength(0));
    expect(screen.queryByRole('status', { name: /need your review/ })).not.toBeInTheDocument();
  });
});
