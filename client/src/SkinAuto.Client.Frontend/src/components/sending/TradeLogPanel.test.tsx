import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import type { TradeLogResponse } from '../../api/generated/model';
import { tradeLogEntry } from '../../test/fixtures';
import { capture, fail, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { TradeLogPanel } from './TradeLogPanel';

afterEach(cleanup);

const entry = (over: Partial<TradeLogResponse>) =>
  tradeLogEntry({
    tradeOfferId: '111',
    headline: null,
    partner: 'bot9',
    resolution: null,
    updatedAt: '2026-01-01T00:00:00Z',
    ...over
  });

const resolution = (id: string, action: 'allow' | 'deny') => `/api/steam/confirmations/${id}/${action}`;

describe('TradeLogPanel', () => {
  it('renders the empty state when there is no activity', async () => {
    respond('/api/trade-log', []);
    renderWithClient(<TradeLogPanel />);

    expect(await screen.findByText('No trade activity yet')).toBeInTheDocument();
  });

  it('renders a confirmed trade in the table', async () => {
    respond('/api/trade-log', [entry({ status: 'confirmed' })]);
    renderWithClient(<TradeLogPanel />);

    expect(await screen.findByText('Confirmed')).toBeInTheDocument();
    expect(screen.getByText('Trade (Outgoing)')).toBeInTheDocument();
  });

  // A market confirmation has no direction, and a held one has not been matched to a trade yet, so the type reads
  // bare rather than carrying an empty bracket.
  it('leaves the direction off a confirmation that has none', async () => {
    respond('/api/trade-log', [entry({ kind: 'market', direction: null, status: 'confirmed' })]);
    renderWithClient(<TradeLogPanel />);

    expect(await screen.findByText('Market')).toBeInTheDocument();
  });

  it('tags trades as auto or manual', async () => {
    respond('/api/trade-log', [
      entry({ tradeOfferId: 'a', status: 'confirmed', resolution: 'auto' }),
      entry({ tradeOfferId: 'm', status: 'confirmed', resolution: 'manual' })
    ]);
    renderWithClient(<TradeLogPanel />);

    expect(await screen.findByText('Auto')).toBeInTheDocument();
    expect(screen.getByText('Manual')).toBeInTheDocument();
  });

  it('allows a held confirmation after confirming the dialog', async () => {
    respond('/api/trade-log', [entry({ tradeOfferId: '222', status: 'unmatched_held', direction: 'in' })]);
    const resolve = capture(resolution('222', 'allow'), 'post', { accepted: true });
    renderWithClient(<TradeLogPanel />);

    await userEvent.click(await screen.findByRole('button', { name: 'Allow' }));
    expect(resolve).toHaveLength(0);
    await userEvent.click(await screen.findByRole('button', { name: 'Approve confirmation' }));

    await waitFor(() => expect(resolve).toHaveLength(1));
  });

  it('does not resolve when the dialog is cancelled', async () => {
    respond('/api/trade-log', [entry({ tradeOfferId: '222', status: 'unmatched_held', direction: 'in' })]);
    const resolve = capture(resolution('222', 'allow'), 'post', { accepted: true });
    renderWithClient(<TradeLogPanel />);

    await userEvent.click(await screen.findByRole('button', { name: 'Allow' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Cancel' }));

    expect(resolve).toHaveLength(0);
  });

  it('denies a held confirmation after confirming the dialog', async () => {
    respond('/api/trade-log', [entry({ tradeOfferId: '333', status: 'unmatched_held' })]);
    const resolve = capture(resolution('333', 'deny'), 'post', { accepted: false });
    renderWithClient(<TradeLogPanel />);

    await userEvent.click(await screen.findByRole('button', { name: 'Deny' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Deny confirmation' }));

    await waitFor(() => expect(resolve).toHaveLength(1));
  });

  it('labels a market confirmation and shows its Steam headline', async () => {
    respond('/api/trade-log', [
      entry({
        tradeOfferId: '2938944632025665330',
        kind: 'market',
        headline: 'Community Market',
        summary: 'Purchase confirmation needed',
        partner: null,
        direction: null,
        status: 'unmatched_held'
      })
    ]);
    renderWithClient(<TradeLogPanel />);

    expect(await screen.findByText('Market')).toBeInTheDocument();
    expect(screen.getAllByText('Community Market').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Purchase confirmation needed').length).toBeGreaterThan(0);
  });

  it('shows why a confirmation could not be resolved', async () => {
    respond('/api/trade-log', [entry({ tradeOfferId: '444', status: 'unmatched_held' })]);
    fail(resolution('444', 'allow'), 'That confirmation is no longer pending on Steam.', 500, 'post');
    renderWithClient(<TradeLogPanel />);

    await userEvent.click(await screen.findByRole('button', { name: 'Allow' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Approve confirmation' }));

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(screen.getByText('That confirmation is no longer pending on Steam.')).toBeInTheDocument();
  });
});
