import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { cleanup, screen } from '@testing-library/react';
import i18n from '../i18n';
import { axeViolations } from '../test/a11y';
import { renderWithClient } from '../test/renderWithClient';
import { respond } from '../test/http';
import {
  botStatus,
  buyItem,
  operator,
  purchase,
  sellItem,
  settings,
  steamStatus,
  tradeLogEntry
} from '../test/fixtures';
import { ActivityLog } from '../components/ActivityLog';
import { Buying } from './Buying';
import { Operators } from './Operators';
import { Selling } from './Selling';
import { Settings } from './Settings';
import { Steam } from './Steam';

const t = (key: string) => i18n.t(key);

beforeEach(() => {
  respond('/api/operators', [
    operator(),
    operator({ id: 'steam', status: 'not_set_up', balance: null, currency: null })
  ]);
  respond('/api/operators/steam', { operator: operator({ id: 'steam' }), termsAcceptedAt: null });
  respond(
    '/api/bot/status',
    botStatus({ today: [{ operator: 'tm', currency: 'usd', purchases: 1, spent: 9.5, sales: 1, earned: 40 }] })
  );
  respond('/api/buying', [buyItem()]);
  respond('/api/buying/market', { b1: { price: 11, bid: 9, myBid: 9, position: 1 } });
  respond('/api/selling', [sellItem()]);
  respond('/api/selling/market', {});
  respond('/api/settings', settings());
  respond('/api/steam/status', steamStatus());
  respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
  respond('/api/trade-log', [tradeLogEntry()]);
  respond('/api/bot/purchases', [purchase()]);
});

afterEach(cleanup);

// Each route at the state a user spends their time in: populated, not empty and not loading.
describe('accessibility', () => {
  it('Buying has no axe violations', async () => {
    const { container } = renderWithClient(<Buying />);
    await screen.findByText(buyItem().name);

    expect(await axeViolations(container)).toEqual([]);
  });

  it('Selling has no axe violations', async () => {
    const { container } = renderWithClient(<Selling />);
    await screen.findByText(sellItem().name);

    expect(await axeViolations(container)).toEqual([]);
  });

  it('Operators has no axe violations', async () => {
    const { container } = renderWithClient(<Operators />);
    await screen.findByText(t('operators.tm.name'));

    expect(await axeViolations(container)).toEqual([]);
  });

  it('Steam has no axe violations', async () => {
    const { container } = renderWithClient(<Steam />);
    await screen.findByText(tradeLogEntry().headline!);

    expect(await axeViolations(container)).toEqual([]);
  });

  it('Settings has no axe violations', async () => {
    const { container } = renderWithClient(<Settings />);
    await screen.findByRole('checkbox', { name: /Desktop notifications/ });

    expect(await axeViolations(container)).toEqual([]);
  });

  it('the activity log has no axe violations', async () => {
    const { container } = renderWithClient(<ActivityLog />);
    await screen.findByText(purchase().marketHashName);

    expect(await axeViolations(container)).toEqual([]);
  });
});
