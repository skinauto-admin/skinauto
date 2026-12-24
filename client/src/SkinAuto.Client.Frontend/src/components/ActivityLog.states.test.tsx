import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { cleanup, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ActivityLog } from './ActivityLog';
import { renderWithClient } from '../test/renderWithClient';
import { fail, failThenRespond, hang, respond } from '../test/http';
import { operator, purchase, settings } from '../test/fixtures';

beforeEach(() => {
  respond('/api/settings', settings({ activityCollapsed: false }));
  respond('/api/operators', [operator()]);
});

afterEach(cleanup);

describe('ActivityLog states', () => {
  it('spins rather than claiming no activity while the first read is in flight', async () => {
    hang('/api/bot/purchases');

    renderWithClient(<ActivityLog />);

    expect(await screen.findByRole('status', { name: 'Loading' })).toBeInTheDocument();
    expect(screen.queryByText('No activity yet')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('says there is no activity yet when the log is empty', async () => {
    respond('/api/bot/purchases', []);

    renderWithClient(<ActivityLog />);

    expect(await screen.findByText('No activity yet')).toBeInTheDocument();
  });

  it('renders a row per entry with its item, price and status', async () => {
    respond('/api/bot/purchases', [
      purchase({ id: 'a', marketHashName: 'AK-47 | Redline (Field-Tested)', price: 9.5, status: 'purchased' }),
      purchase({ id: 'b', marketHashName: 'AWP | Asiimov (Field-Tested)', price: 40, status: 'unconfirmed' })
    ]);

    renderWithClient(<ActivityLog />);

    const rows = await screen.findAllByRole('listitem');
    expect(rows).toHaveLength(2);
    expect(within(rows[0]).getByText('AK-47 | Redline (Field-Tested)')).toBeInTheDocument();
    expect(within(rows[0]).getByText('Purchased')).toBeInTheDocument();
    expect(within(rows[0]).getByText(/9\.50/)).toBeInTheDocument();
    expect(within(rows[1]).getByText('Checking with market')).toBeInTheDocument();
  });

  it('labels system rows by what happened, without a price', async () => {
    respond('/api/bot/purchases', [
      purchase({ id: 'c', status: 'orders_cleared', count: 3, marketHashName: '', price: 0 }),
      purchase({ id: 'u', status: 'update_available', operator: null, marketHashName: '1.4.0', price: 0 })
    ]);

    renderWithClient(<ActivityLog />);

    expect(await screen.findByText('Cleared 3 orders')).toBeInTheDocument();
    expect(screen.getByText(/1\.4\.0/)).toBeInTheDocument();
    expect(screen.queryByText(/0\.00/)).not.toBeInTheDocument();
  });

  // A status the client has no label for is still shown, by its raw name, rather than as an empty pill.
  it('falls back to the raw status for one it has no label for', async () => {
    respond('/api/bot/purchases', [purchase({ status: 'brand_new_status' })]);

    renderWithClient(<ActivityLog />);

    expect(await screen.findByText('brand_new_status')).toBeInTheDocument();
  });

  it('shows the failure, not "no activity", when the log cannot be read', async () => {
    fail('/api/bot/purchases', 'The local service is restarting.');

    renderWithClient(<ActivityLog />);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The local service is restarting.');
    expect(screen.queryByText('No activity yet')).not.toBeInTheDocument();
  });

  it('recovers on Retry', async () => {
    failThenRespond('/api/bot/purchases', 'down', [purchase({ marketHashName: 'M4A4 | Howl (Minimal Wear)' })]);

    renderWithClient(<ActivityLog />);
    await userEvent.click(await screen.findByRole('button', { name: 'Retry' }));

    expect(await screen.findByText('M4A4 | Howl (Minimal Wear)')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it.each([
    [20_000, 'Last just now'],
    [5 * 60_000, 'Last 5m ago'],
    [3 * 3_600_000, 'Last 3h ago']
  ])('says how long ago the newest entry was (%i ms)', async (age, label) => {
    respond('/api/bot/purchases', [purchase({ timestamp: new Date(Date.now() - age).toISOString() })]);

    renderWithClient(<ActivityLog />);

    expect(await screen.findByText(label)).toBeInTheDocument();
  });

  it('dates an entry older than a day', async () => {
    const old = new Date(Date.now() - 3 * 86_400_000);
    respond('/api/bot/purchases', [purchase({ timestamp: old.toISOString() })]);

    renderWithClient(<ActivityLog />);

    expect(await screen.findByText(`Last ${old.toLocaleDateString()}`)).toBeInTheDocument();
  });

  it('labels a market that failed and recovered, and listings cleared', async () => {
    respond('/api/bot/purchases', [
      purchase({ id: 'f', status: 'venue_failing', stage: 'HTTP 503', marketHashName: '', price: 0 }),
      purchase({ id: 'r', status: 'venue_recovered', marketHashName: '', price: 0 }),
      purchase({ id: 's', status: 'sales_cleared', count: 2, marketHashName: '', price: 0 })
    ]);

    renderWithClient(<ActivityLog />);

    expect(await screen.findByText('Market unreachable')).toBeInTheDocument();
    expect(screen.getByText(/HTTP 503/)).toBeInTheDocument();
    expect(screen.getByText('Market reachable again')).toBeInTheDocument();
    expect(screen.getByText('Cleared 2 listings')).toBeInTheDocument();
  });

  // Rows written before the currency was stamped on them show the venue's live currency rather than a bare number.
  it('prices an old row without a currency in its venue currency', async () => {
    respond('/api/operators', [operator({ currency: 'eur' })]);
    respond('/api/bot/purchases', [purchase({ currency: null, price: 7 })]);

    renderWithClient(<ActivityLog />);

    expect(await screen.findByText('€7.00')).toBeInTheDocument();
  });
});
