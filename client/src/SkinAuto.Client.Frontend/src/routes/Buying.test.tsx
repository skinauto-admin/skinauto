import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import type { OperatorResponse, OperatorResponseId } from '../api/generated/model';
import { respond } from '../test/http';
import { Buying } from './Buying';

afterEach(cleanup);

const venue = (id: OperatorResponseId, balance: number | null, currency: string | null): OperatorResponse => ({
  id,
  status: 'ready',
  enabled: true,
  pollIntervalSeconds: 10,
  effectiveIntervalSeconds: 10,
  watchedItems: 0,
  waitingForLock: 0,
  liveFeedEnabled: false,
  supportsLiveFeed: false,
  activity: 'working',
  currency,
  balance,
  minPrice: 0.5,
  priceTick: 0.01,
  problems: []
});

function setup(operators: OperatorResponse[]) {
  respond('/api/operators', operators);
  respond('/api/bot/status', {
    buying: false,
    selling: false,
    lastEventAt: null,
    today: [],
    canToggleDryRun: true,
    dryRun: false
  });
  respond('/api/buying', []);
  respond('/api/buying/market', {});

  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <Buying />
    </QueryClientProvider>
  );
}

describe('Buying route', () => {
  it('renders the stat cards', async () => {
    setup([venue('tm', 12.5, 'usd')]);

    expect(await screen.findByText('$12.50')).toBeInTheDocument();
    expect(screen.getByText('Balance')).toBeInTheDocument();
    expect(screen.getByText('Active watches')).toBeInTheDocument();
  });

  // Two venues hold money in two currencies and nothing may add them up, so the card lists them rather than picking one.
  it('lists a balance per venue, each in its own currency', async () => {
    setup([venue('tm', 12.5, 'usd'), venue('steam', 247, 'uah')]);

    expect(await screen.findByText('$12.50')).toBeInTheDocument();
    expect(screen.getByText('UAH 247.00')).toBeInTheDocument();
    expect(screen.getByText('market.com')).toBeInTheDocument();
    expect(screen.getByText('Steam Market')).toBeInTheDocument();
  });

  // The old card said "Awaiting first sync" underneath a real balance, which was the one thing it could not be.
  it('only says it is awaiting a sync when an amount is actually missing', async () => {
    setup([venue('tm', 12.5, 'usd')]);

    await screen.findByText('$12.50');
    expect(screen.queryByText('Awaiting first sync')).not.toBeInTheDocument();
  });

  it('says a venue is still syncing when its balance has not arrived', async () => {
    setup([venue('tm', null, 'usd')]);

    expect(await screen.findByText('Awaiting first sync')).toBeInTheDocument();
  });

  it('asks for a market when no venue is ready', async () => {
    setup([]);

    expect(await screen.findByText('Set up a market')).toBeInTheDocument();
  });
});
