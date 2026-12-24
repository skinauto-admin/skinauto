import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';

vi.mock('@tanstack/react-router', () => ({
  Link: (props: { children?: unknown }) => <a href="#">{props.children as never}</a>
}));

import type { OperatorResponse, OperatorResponseStatus } from '../api/generated/model';
import { getGetOperatorsQueryKey } from '../api/generated/operators/operators';
import { capture, respond } from '../test/http';
import { renderWithClient } from '../test/renderWithClient';
import { Operators } from './Operators';

afterEach(cleanup);

const tm: OperatorResponse = {
  id: 'tm',
  status: 'ready',
  enabled: true,
  pollIntervalSeconds: 30,
  effectiveIntervalSeconds: 30,
  watchedItems: 4,
  waitingForLock: 0,
  liveFeedEnabled: true,
  supportsLiveFeed: true,
  activity: 'working',
  currency: 'eur',
  balance: 12.4,
  minPrice: 0.5,
  priceTick: 0.01,
  problems: []
};

const steam: OperatorResponse = {
  id: 'steam',
  status: 'not_set_up',
  enabled: false,
  pollIntervalSeconds: 10,
  effectiveIntervalSeconds: 10,
  watchedItems: 0,
  waitingForLock: 0,
  liveFeedEnabled: false,
  supportsLiveFeed: false,
  activity: 'working',
  currency: null,
  balance: null,
  minPrice: 0.5,
  priceTick: 0.01,
  problems: [{ messageKey: 'operators.steam.noConsent', message: 'raw', deepLink: '/operators', detail: null }]
};

function setup(operator: Partial<OperatorResponse> = {}) {
  respond('/api/operators', [{ ...tm, ...operator }]);
  return renderWithClient(<Operators />);
}

function setupSteam(operator: Partial<OperatorResponse> = {}, termsAcceptedAt: string | null = null) {
  const row = { ...steam, ...operator };
  respond('/api/operators', [row]);
  respond('/api/operators/steam', { operator: row, termsAcceptedAt });
  return renderWithClient(<Operators />);
}

// Opens the card unless it already opened itself (a venue needing setup does, on arrival).
async function expand(name: RegExp) {
  const head = await screen.findByRole('button', { name });
  if (head.getAttribute('aria-expanded') !== 'true') {
    await userEvent.click(head);
  }
  await waitFor(() => expect(head.getAttribute('aria-expanded')).toBe('true'));
}

function setupBoth(tmRow: Partial<OperatorResponse>, steamRow: Partial<OperatorResponse>) {
  const rows = [
    { ...tm, ...tmRow },
    { ...steam, ...steamRow }
  ];
  respond('/api/operators', rows);
  respond('/api/operators/steam', { operator: rows[1], termsAcceptedAt: null });
  return renderWithClient(<Operators />);
}

async function expanded(name: RegExp) {
  return (await screen.findByRole('button', { name })).getAttribute('aria-expanded');
}

const TM = / market\.com settings$/;
const STEAM = / Steam Market settings$/;

describe('Operators', () => {
  it('lets both venues be open at once', async () => {
    setupBoth({}, {});

    await expand(TM);
    await expand(STEAM);

    expect(screen.getByRole('button', { name: TM })).toHaveAttribute('aria-expanded', 'true');
  });

  it('opens a venue that needs attention on arrival, and leaves a ready one shut', async () => {
    setupBoth({ status: 'needs_attention' }, { status: 'ready' });

    expect(await expanded(TM)).toBe('true');
    expect(await expanded(STEAM)).toBe('false');
  });

  // The Steam Market is optional: someone trading on market.com alone must not have it spring open on every visit.
  it('leaves an unset-up venue shut once another is ready', async () => {
    setupBoth({ status: 'ready' }, { status: 'not_set_up' });

    expect(await expanded(STEAM)).toBe('false');
  });

  it('opens unset-up venues on first-time setup, when nothing is ready yet', async () => {
    setupBoth({ status: 'not_set_up' }, { status: 'not_set_up' });

    expect(await expanded(TM)).toBe('true');
    expect(await expanded(STEAM)).toBe('true');
  });

  it('does not close a card that opened itself once a later poll says it is ready', async () => {
    const { queryClient } = setupBoth({ status: 'needs_attention' }, { status: 'ready' });
    expect(await expanded(TM)).toBe('true');

    queryClient.setQueryData(getGetOperatorsQueryKey(), [
      { ...tm, status: 'ready' },
      { ...steam, status: 'ready' }
    ]);

    await waitFor(() => expect(screen.getByRole('button', { name: TM })).toHaveAttribute('aria-expanded', 'true'));
  });

  // The Steam *market* is a venue; the Steam *account* is custody and keeps its own section, so the card is named for
  // the market and never just "Steam".
  it('lists the trading venues', async () => {
    setup();

    expect(await screen.findByText('market.com')).toBeInTheDocument();
    expect(screen.queryByText('Steam')).not.toBeInTheDocument();
  });

  // Read order, not registration order: the wire hands them over in whatever order DI built them.
  it('puts the Steam market above market.com', async () => {
    respond('/api/operators', [tm, steam]);
    respond('/api/operators/steam', { operator: steam, termsAcceptedAt: null });
    renderWithClient(<Operators />);

    const names = (await screen.findAllByRole('button', { name: / settings$/ })).map((b) =>
      b.getAttribute('aria-label')
    );

    expect(names).toEqual(['Show Steam Market settings', 'Show market.com settings']);
  });

  it.each<[OperatorResponseStatus, string]>([
    ['not_set_up', 'Not set up'],
    ['needs_attention', 'Needs attention'],
    ['paused', 'Paused'],
    ['ready', 'Ready']
  ])('labels the %s status', async (status, label) => {
    setup({ status });

    expect(await screen.findAllByText(label)).not.toHaveLength(0);
  });

  it('shows the balance in the venue own currency', async () => {
    setup();

    expect(await screen.findByText('€12.40 · EUR')).toBeInTheDocument();
  });

  it('summarises the first problem instead of the balance', async () => {
    setup({
      status: 'needs_attention',
      minPrice: 0.5,
      priceTick: 0.01,
      problems: [{ messageKey: 'operators.tm.noTradeLink', message: 'raw', deepLink: null, detail: null }]
    });

    expect(await screen.findAllByText(/market\.com is missing your Steam trade link/)).not.toHaveLength(0);
    expect(screen.queryByText('€12.40 · EUR')).not.toBeInTheDocument();
  });

  // The fix for this one is not in this app at all: the setting lives on the venue's own site, so the link has to leave
  // the app instead of becoming a route that does not exist.
  it('opens an absolute fix link in the system browser', async () => {
    const opened = capture('/api/open-external', 'post');
    setup({
      status: 'needs_attention',
      minPrice: 0.5,
      priceTick: 0.01,
      problems: [
        {
          messageKey: 'operators.tm.noSteamApiKey',
          message: 'raw',
          deepLink: 'https://steamcommunity.com/dev/apikey',
          detail: null
        }
      ]
    });

    await expand(TM);
    await userEvent.click((await screen.findAllByRole('button', { name: 'Fix this' }))[0]);

    await waitFor(() => expect(opened).toEqual([{ url: 'https://steamcommunity.com/dev/apikey' }]));
  });

  it("quotes the market's own reason for refusing the online ping", async () => {
    setup({
      status: 'needs_attention',
      minPrice: 0.5,
      priceTick: 0.01,
      problems: [
        { messageKey: 'operators.tm.pingRejected', message: 'raw', deepLink: '/steam', detail: 'Invalid trade link' }
      ]
    });

    expect(await screen.findAllByText(/refusing to put your account online: "Invalid trade link"/)).not.toHaveLength(0);
  });

  it('falls back to the message the venue sent for a key it has no translation for', async () => {
    setup({
      status: 'needs_attention',
      minPrice: 0.5,
      priceTick: 0.01,
      problems: [
        { messageKey: 'operators.tm.somethingNew', message: 'Something new went wrong.', deepLink: null, detail: null }
      ]
    });

    expect(await screen.findAllByText('Something new went wrong.')).not.toHaveLength(0);
  });

  // The gap this closes: the card said whether the venue was usable, never whether the bot was actually working it.
  it('says the bot is working a venue', async () => {
    setup({ activity: 'working' });

    expect(await screen.findByText('Working')).toBeInTheDocument();
  });

  // Said out loud rather than left blank: a card showing nothing is exactly what made a stopped bot look like a broken one.
  it('says the bot is not running', async () => {
    setup({ activity: 'idle' });

    expect(await screen.findByText('Not running')).toBeInTheDocument();
  });

  // Before the first pass completes there is nothing to claim, and "working" would be claiming it.
  it('says a venue is still starting up before its first pass', async () => {
    setup({ activity: 'starting' });

    expect(await screen.findByText('Starting…')).toBeInTheDocument();
  });

  // "Starting up" about a market that will never start is a lie; the status pill is what to read there.
  it('says nothing about activity for a venue that is not ready', async () => {
    setup({ status: 'not_set_up', activity: 'starting' });

    await screen.findByText('market.com');
    expect(screen.queryByText(/Starting/)).not.toBeInTheDocument();
  });

  // A venue erroring used to be invisible: caught, logged to a file nobody opens, every surface still reading healthy.
  it('says a venue is hitting errors', async () => {
    setup({ activity: 'failing' });

    expect(await screen.findByText('Errors')).toBeInTheDocument();
  });

  // Readable without opening Selling: nothing is wrong, so it sits beside the balance rather than replacing it.
  it('says on the head when copies are waiting for a lock', async () => {
    setup({ waitingForLock: 2 });

    expect(await screen.findByText(/2 waiting for lock/)).toBeInTheDocument();
  });

  it('starts every venue collapsed', async () => {
    setup();

    expect(await screen.findByRole('button', { name: /Show market\.com settings/ })).toBeInTheDocument();
  });

  it('saves the market api key', async () => {
    const keys = capture('/api/operators/tm/credentials', 'put', tm);
    setup({ status: 'not_set_up', enabled: false, currency: null, balance: null });
    await expand(TM);

    await userEvent.type(screen.getByPlaceholderText(/Paste your market secret key/i), 'secret');
    await userEvent.click(screen.getByRole('button', { name: 'Save key' }));

    await waitFor(() => expect(keys).toEqual([{ apiKey: 'secret' }]));
  });

  it('saves the venue own settings by itself', async () => {
    const saves = capture('/api/operators/tm', 'put', tm);
    setup();
    await expand(TM);

    await userEvent.clear(screen.getByLabelText('Polling interval (seconds)'));
    await userEvent.type(screen.getByLabelText('Polling interval (seconds)'), '45');

    await waitFor(() =>
      expect(saves).toContainEqual({ pollIntervalSeconds: 45, liveFeedEnabled: true, enabled: true })
    );
    expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument();
  });

  // A cleared box is not a setting yet, and the venue refuses anything under a second anyway.
  it('does not write an emptied interval', async () => {
    const saves = capture('/api/operators/tm', 'put', tm);
    setup();
    await expand(TM);

    await userEvent.clear(screen.getByLabelText('Polling interval (seconds)'));

    expect(saves).toHaveLength(0);
  });

  // A half-typed interval must not ride along with a pause, so the toggle sends what is stored, not the draft.
  it('says the currency is still being detected', async () => {
    setup({ currency: null, balance: null });
    await expand(TM);

    expect(screen.getByText('Detecting…')).toBeInTheDocument();
  });

  // Nothing is detected until there is a key to read the balance with, so "Detecting…" would spin forever.
  it('says the currency comes with setup on a venue that is not set up', async () => {
    setup({ status: 'not_set_up', currency: null, balance: null });
    await expand(TM);

    expect(screen.queryByText('Detecting…')).not.toBeInTheDocument();
    expect(screen.getByText('Shown once set up')).toBeInTheDocument();
  });

  // A rejected key never reads a balance and a paused venue is never asked for one, so neither will detect anything.
  it.each(['needs_attention', 'paused'] as const)(
    'shows no currency rather than detecting forever when %s',
    async (status) => {
      setup({ status, currency: null, balance: null, problems: [] });
      await expand(TM);

      expect(screen.queryByText('Detecting…')).not.toBeInTheDocument();
    }
  );

  // A user who asks for 5 seconds across fifty items is getting seventeen, and the card has to say so rather than echo
  // the number they typed back at them.
  it('says what the interval actually works out to when the watch list outruns it', async () => {
    setup({ pollIntervalSeconds: 5, effectiveIntervalSeconds: 17, watchedItems: 50 });
    await expand(TM);

    expect(screen.getByText(/50 items take 17s to get through/)).toBeInTheDocument();
  });

  it('stays quiet when the interval is the one asked for', async () => {
    setup();
    await expand(TM);

    expect(screen.queryByText(/items take \d+s to get through/)).not.toBeInTheDocument();
  });

  it('hides the live feed toggle for a venue that has none', async () => {
    setup({ supportsLiveFeed: false });
    await expand(TM);

    expect(screen.queryByText('Realtime feed (WebSocket)')).not.toBeInTheDocument();
  });

  describe('Steam', () => {
    it('names the market rather than the account', async () => {
      setupSteam();

      expect(await screen.findByText('Steam Market')).toBeInTheDocument();
    });

    // Accepting is the whole of this venue's setup, so the gate stands where another venue's key field would.
    it('gates on the terms, and accepting turns the venue on', async () => {
      const accepts = capture('/api/operators/steam/consent', 'put', {
        operator: { ...steam, enabled: true },
        termsAcceptedAt: '2026-09-13T10:00:00Z'
      });
      setupSteam();
      await expand(STEAM);

      expect(screen.getByText(/prohibits automated access to Steam/)).toBeInTheDocument();
      await userEvent.click(screen.getByRole('checkbox'));
      await userEvent.click(screen.getByRole('button', { name: 'Turn on Steam trading' }));

      await waitFor(() => expect(accepts).toHaveLength(1));
    });

    it('will not let the terms be accepted unread', async () => {
      setupSteam();
      await expand(STEAM);

      expect(screen.getByRole('button', { name: 'Turn on Steam trading' }).hasAttribute('disabled')).toBe(true);
    });

    // Connecting Steam comes first: there is no point accepting the risk of a market the app cannot reach yet.
    it('asks for a Steam connection before the terms', async () => {
      setupSteam({
        problems: [{ messageKey: 'operators.steam.noSession', message: 'raw', deepLink: '/steam', detail: null }]
      });
      await expand(STEAM);

      expect(screen.getAllByText(/Connect Steam before trading/).length).toBeGreaterThan(0);
      expect(screen.queryByRole('button', { name: 'Turn on Steam trading' })).not.toBeInTheDocument();
    });

    it('shows the settings once the terms are accepted', async () => {
      setupSteam({ status: 'ready', enabled: true, currency: 'uah', balance: 247 }, '2026-09-13T10:00:00Z');
      await expand(STEAM);

      expect(screen.getByLabelText('Polling interval (seconds)')).toBeInTheDocument();
      expect(screen.getByText('UAH')).toBeInTheDocument();
    });

    // No pause switch, the same as every other venue's card: trading here is allowed exactly when the risk has been
    // acknowledged, so the save carries nothing that could change that.
    it('saves the interval by itself, and sends nothing else', async () => {
      const saves = capture('/api/operators/steam', 'put', {
        operator: steam,
        termsAcceptedAt: '2026-09-13T10:00:00Z'
      });
      setupSteam({ status: 'ready', enabled: true }, '2026-09-13T10:00:00Z');
      await expand(STEAM);

      await userEvent.clear(screen.getByLabelText('Polling interval (seconds)'));
      await userEvent.type(screen.getByLabelText('Polling interval (seconds)'), '30');

      await waitFor(() => expect(saves).toContainEqual({ pollIntervalSeconds: 30 }));
      expect(screen.queryByRole('button', { name: 'Save changes' })).not.toBeInTheDocument();
    });

    it('hides the live feed toggle, because Steam has nothing resembling one', async () => {
      setupSteam({ status: 'ready', enabled: true }, '2026-09-13T10:00:00Z');
      await expand(STEAM);

      expect(screen.queryByText('Realtime feed (WebSocket)')).not.toBeInTheDocument();
    });
  });
});
