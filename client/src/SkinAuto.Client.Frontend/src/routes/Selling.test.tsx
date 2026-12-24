import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { botStatus } from '../test/fixtures';
import { respond } from '../test/http';
import { Selling } from './Selling';

afterEach(cleanup);

describe('Selling route', () => {
  it('renders selling stat cards', async () => {
    respond('/api/selling', []);
    respond('/api/selling/market', {});
    respond(
      '/api/bot/status',
      botStatus({
        selling: true,
        today: [{ operator: 'tm', currency: 'usd', purchases: 0, spent: 0, sales: 3, earned: 0.078 }],
        canToggleDryRun: false
      })
    );

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <Selling />
      </QueryClientProvider>
    );

    expect(await screen.findByText('Active listings')).toBeInTheDocument();
    expect(screen.getByText('Sales today')).toBeInTheDocument();
    expect(await screen.findByText('3x')).toBeInTheDocument();
    expect(screen.getByText('$0.078')).toBeInTheDocument();
  });

  it('says nothing sold when the day is empty', async () => {
    respond('/api/selling', []);
    respond('/api/selling/market', {});
    respond('/api/bot/status', botStatus({ selling: true, canToggleDryRun: false }));

    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <Selling />
      </QueryClientProvider>
    );

    expect(await screen.findByText('No items sold today')).toBeInTheDocument();
  });
});
