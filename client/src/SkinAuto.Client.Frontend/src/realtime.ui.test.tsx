import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, cleanup, screen } from '@testing-library/react';
import i18n from './i18n';
import { renderWithClient } from './test/renderWithClient';
import { respond } from './test/http';
import { botStatus, operator, purchase, settings, steamStatus, tradeLogEntry } from './test/fixtures';
import { ActivityLog } from './components/ActivityLog';
import { SteamSection } from './components/sending/SteamSection';
import { Buying } from './routes/Buying';
import { Selling } from './routes/Selling';

// A hub that never touches the network: the test raises the server's events itself, and everything after that - the
// invalidation, the refetch over msw, the re-render - is the app's real path.
const events: Record<string, () => void> = {};
vi.mock('@microsoft/signalr', () => ({
  LogLevel: { Warning: 3 },
  HubConnectionBuilder: class {
    withUrl() {
      return this;
    }
    withAutomaticReconnect() {
      return this;
    }
    configureLogging() {
      return this;
    }
    build() {
      return {
        on: (name: string, handler: () => void) => {
          events[name] = handler;
        },
        onreconnected: () => {},
        onclose: () => {},
        start: () => Promise.resolve()
      };
    }
  }
}));

const { connectRealtime } = await import('./realtime');

function renderLive(ui: React.ReactNode) {
  const rendered = renderWithClient(ui);
  connectRealtime(rendered.queryClient);
  return rendered;
}

const push = (event: string) => act(() => events[event]());

beforeEach(() => {
  respond('/api/settings', settings({ activityCollapsed: false }));
  respond('/api/operators', [operator()]);
  respond('/api/operators/steam', { operator: operator({ id: 'steam' }), termsAcceptedAt: null });
  respond('/api/bot/status', botStatus());
  respond('/api/buying', []);
  respond('/api/buying/market', {});
  respond('/api/selling', []);
  respond('/api/selling/market', {});
});

afterEach(cleanup);

describe('pushed updates reach the screen', () => {
  it('activityChanged brings a new purchase into the log', async () => {
    respond('/api/bot/purchases', []);
    renderLive(<ActivityLog />);
    expect(await screen.findByText('No activity yet')).toBeInTheDocument();

    respond('/api/bot/purchases', [purchase({ marketHashName: 'Desert Eagle | Blaze (Factory New)' })]);
    push('activityChanged');

    expect(await screen.findByText('Desert Eagle | Blaze (Factory New)')).toBeInTheDocument();
  });

  it('activityChanged refreshes the Steam trade log too', async () => {
    respond('/api/steam/status', steamStatus());
    respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
    respond('/api/trade-log', []);
    renderLive(<SteamSection />);
    expect(await screen.findByText(i18n.t('sending.log.emptyTitle'))).toBeInTheDocument();

    respond('/api/trade-log', [tradeLogEntry({ headline: 'Sold to a buyer' })]);
    push('activityChanged');

    expect(await screen.findByText('Sold to a buyer')).toBeInTheDocument();
  });

  it('botStatusChanged updates the day totals', async () => {
    renderLive(<Selling />);
    expect(await screen.findByText(i18n.t('selling.stat.soldEmpty'))).toBeInTheDocument();

    respond(
      '/api/bot/status',
      botStatus({
        today: [{ operator: 'tm', currency: 'usd', purchases: 0, spent: 0, sales: 2, earned: 31.5 }]
      })
    );
    push('botStatusChanged');

    expect(await screen.findByText('$31.50')).toBeInTheDocument();
    expect(screen.queryByText(i18n.t('selling.stat.soldEmpty'))).not.toBeInTheDocument();
  });

  it('balanceChanged refreshes the wallet', async () => {
    respond('/api/operators', [operator({ balance: 25 })]);
    renderLive(<Buying />);
    expect(await screen.findByText('$25.00')).toBeInTheDocument();

    respond('/api/operators', [operator({ balance: 15.5 })]);
    push('balanceChanged');

    expect(await screen.findByText('$15.50')).toBeInTheDocument();
  });

  it('steamStatusChanged moves the Steam page on once the account is connected', async () => {
    respond('/api/steam/status', steamStatus({ connected: false, linked: false, backupsAcknowledged: false }));
    renderLive(<SteamSection />);
    expect(await screen.findByText(i18n.t('sending.connect.title'))).toBeInTheDocument();

    respond('/api/steam/status', steamStatus({ linked: false, backupsAcknowledged: false }));
    push('steamStatusChanged');

    expect(await screen.findByText(i18n.t('sending.link.title'))).toBeInTheDocument();
    expect(screen.queryByText(i18n.t('sending.connect.title'))).not.toBeInTheDocument();
  });
});
