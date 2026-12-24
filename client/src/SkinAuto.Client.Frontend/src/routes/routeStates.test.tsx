import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { cleanup, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import i18n from '../i18n';
import { renderWithClient } from '../test/renderWithClient';
import { fail, failThenRespond, hang, respond } from '../test/http';
import { botStatus, buyItem, operator, sellItem, settings, steamStatus } from '../test/fixtures';
import { Buying } from './Buying';
import { Operators } from './Operators';
import { Selling } from './Selling';
import { Settings } from './Settings';
import { Steam } from './Steam';

const t = (key: string) => i18n.t(key);

beforeEach(() => {
  respond('/api/operators', [operator()]);
  respond('/api/operators/steam', { operator: operator({ id: 'steam' }), termsAcceptedAt: null });
  respond('/api/bot/status', botStatus());
  respond('/api/buying', []);
  respond('/api/buying/market', {});
  respond('/api/selling', []);
  respond('/api/selling/market', {});
  respond('/api/settings', settings());
  respond('/api/steam/status', steamStatus());
  respond('/api/trade-log', []);
  respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
});

afterEach(cleanup);

describe('Buying route', () => {
  it('shows neither the list nor "no items" while the list is loading', async () => {
    hang('/api/buying');

    renderWithClient(<Buying />);

    expect(await screen.findByRole('status', { name: 'Loading' })).toBeInTheDocument();
    expect(screen.queryByText(t('dashboard.buying.emptyTitle'))).not.toBeInTheDocument();
  });

  it('invites the first item when the list is empty', async () => {
    renderWithClient(<Buying />);

    expect(await screen.findByText(t('dashboard.buying.emptyTitle'))).toBeInTheDocument();
  });

  it('lists the configured items', async () => {
    respond('/api/buying', [buyItem({ name: 'AK-47 | Redline (Field-Tested)' })]);

    renderWithClient(<Buying />);

    expect(await screen.findByText('AK-47 | Redline (Field-Tested)')).toBeInTheDocument();
  });

  it('shows why the list failed instead of an empty list', async () => {
    fail('/api/buying', 'Local service unavailable.');

    renderWithClient(<Buying />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Local service unavailable.');
    expect(screen.queryByText(t('dashboard.buying.emptyTitle'))).not.toBeInTheDocument();
  });

  it('loads the list on Retry', async () => {
    failThenRespond('/api/buying', 'down', [buyItem({ name: 'Glock-18 | Fade (Factory New)' })]);

    renderWithClient(<Buying />);
    await userEvent.click(await screen.findByRole('button', { name: t('common.retry') }));

    expect(await screen.findByText('Glock-18 | Fade (Factory New)')).toBeInTheDocument();
  });
});

describe('Selling route', () => {
  it('shows neither the list nor "nothing to sell" while the list is loading', async () => {
    hang('/api/selling');

    renderWithClient(<Selling />);

    expect(await screen.findByRole('status', { name: 'Loading' })).toBeInTheDocument();
    expect(screen.queryByText(t('selling.panel.emptyTitle'))).not.toBeInTheDocument();
  });

  it('invites the first item when the list is empty', async () => {
    renderWithClient(<Selling />);

    expect(await screen.findByText(t('selling.panel.emptyTitle'))).toBeInTheDocument();
  });

  it('lists the configured items', async () => {
    respond('/api/selling', [sellItem({ name: 'AWP | Asiimov (Field-Tested)' })]);

    renderWithClient(<Selling />);

    expect(await screen.findByText('AWP | Asiimov (Field-Tested)')).toBeInTheDocument();
  });

  it('shows why the list failed instead of an empty list', async () => {
    fail('/api/selling', 'Local service unavailable.');

    renderWithClient(<Selling />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Local service unavailable.');
    expect(screen.queryByText(t('selling.panel.emptyTitle'))).not.toBeInTheDocument();
  });

  it('loads the list on Retry', async () => {
    failThenRespond('/api/selling', 'down', [sellItem({ name: 'M4A1-S | Printstream (Minimal Wear)' })]);

    renderWithClient(<Selling />);
    await userEvent.click(await screen.findByRole('button', { name: t('common.retry') }));

    expect(await screen.findByText('M4A1-S | Printstream (Minimal Wear)')).toBeInTheDocument();
  });
});

describe('Operators route', () => {
  it('spins while the markets load', async () => {
    hang('/api/operators');

    renderWithClient(<Operators />);

    expect(await screen.findByRole('status', { name: 'Loading' })).toBeInTheDocument();
  });

  it('shows a card per market', async () => {
    respond('/api/operators', [operator({ id: 'tm' }), operator({ id: 'steam', status: 'not_set_up' })]);

    renderWithClient(<Operators />);

    expect(await screen.findByText(t('operators.tm.name'))).toBeInTheDocument();
  });

  it('shows why the markets failed to load, and recovers on Retry', async () => {
    failThenRespond('/api/operators', 'Local service unavailable.', [operator({ id: 'tm' })]);

    renderWithClient(<Operators />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Local service unavailable.');
    await userEvent.click(screen.getByRole('button', { name: t('common.retry') }));
    expect(await screen.findByText(t('operators.tm.name'))).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});

describe('Steam route', () => {
  // The connect wizard is what an unconnected account sees; offering it before the status is known tells a linked user
  // their account is gone.
  it('does not offer to connect Steam while the status is loading', async () => {
    hang('/api/steam/status');

    renderWithClient(<Steam />);

    expect(await screen.findByRole('status', { name: 'Loading' })).toBeInTheDocument();
    expect(screen.queryByText(t('sending.connect.title'))).not.toBeInTheDocument();
  });

  it('offers to connect when Steam is not connected', async () => {
    respond('/api/steam/status', steamStatus({ connected: false, linked: false, backupsAcknowledged: false }));

    renderWithClient(<Steam />);

    expect(await screen.findByText(t('sending.connect.title'))).toBeInTheDocument();
  });

  it('shows the trade log once linked and backed up', async () => {
    renderWithClient(<Steam />);

    expect(await screen.findByText(t('sending.log.emptyTitle'))).toBeInTheDocument();
  });

  it('shows the failure, not the connect wizard, when the status cannot be read', async () => {
    failThenRespond('/api/steam/status', 'Local service unavailable.', steamStatus());

    renderWithClient(<Steam />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Local service unavailable.');
    expect(screen.queryByText(t('sending.connect.title'))).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: t('common.retry') }));
    expect(await screen.findByText(t('sending.log.emptyTitle'))).toBeInTheDocument();
  });

  it('shows why the trade log failed instead of "no trades yet"', async () => {
    fail('/api/trade-log', 'Trade log unavailable.');

    renderWithClient(<Steam />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Trade log unavailable.');
    expect(screen.queryByText(t('sending.log.emptyTitle'))).not.toBeInTheDocument();
  });
});

describe('Settings route', () => {
  it('holds the form back until the stored settings are known', async () => {
    hang('/api/settings');

    renderWithClient(<Settings />);

    expect(await screen.findByText(t('settings.app.title'))).toBeInTheDocument();
    expect(screen.queryByRole('checkbox', { name: /Desktop notifications/ })).not.toBeInTheDocument();
  });

  it('seeds the form from the stored settings', async () => {
    respond('/api/settings', settings({ notificationsEnabled: false, keepRunningOnClose: false }));

    renderWithClient(<Settings />);

    expect(await screen.findByRole('checkbox', { name: /Desktop notifications/ })).not.toBeChecked();
    expect(screen.getByRole('checkbox', { name: /Keep running after closing/ })).not.toBeChecked();
  });

  // Saving replaces the whole object: a form left on its defaults after a failed read would overwrite every stored choice
  // the moment one box was ticked.
  it('offers no form to save over when the settings cannot be read, and recovers on Retry', async () => {
    failThenRespond('/api/settings', 'Local service unavailable.', settings());

    renderWithClient(<Settings />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Local service unavailable.');
    expect(screen.queryByRole('checkbox', { name: /Desktop notifications/ })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: t('common.retry') }));
    expect(await screen.findByRole('checkbox', { name: /Desktop notifications/ })).toBeChecked();
  });
});
