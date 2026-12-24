import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import type { BuyItemResponse } from '../api/generated/model';
import { BuyingPanel } from './BuyingPanel';
import { buyItem, operator } from '../test/fixtures';
import { capture, fail, respond } from '../test/http';

afterEach(cleanup);

const venue = operator({ balance: 10 });

const item = buyItem({
  id: 'buy-1',
  ref: 'Cs2',
  marketUrl: 'https://market.csgo.com/en/AK-47',
  name: 'AK-47 | Redline',
  marketLink: 'https://market.csgo.com/en/AK-47',
  snipeEnabled: true,
  snipePrice: 10
});

function setup(items: BuyItemResponse[] = [item], status: (typeof venue)['status'] = 'ready') {
  respond('/api/buying', items);
  respond('/api/buying/market', { [item.id]: { price: 11, bid: 9, myBid: null, position: null } });
  respond('/api/operators', [{ ...venue, status }]);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <BuyingPanel />
    </QueryClientProvider>
  );
}

describe('BuyingPanel rows', () => {
  it('names the venue and its market on the row', async () => {
    setup();
    await screen.findByText('AK-47 | Redline');

    expect(screen.getByText('market.com')).toBeInTheDocument();
    expect(screen.getByText('CS2')).toBeInTheDocument();
  });

  // The engine skips an item whose venue is not ready, so a row that looks normal while doing nothing reads as a bug.
  it('badges a row whose venue is not ready', async () => {
    setup([item], 'paused');

    expect(await screen.findByText('Venue paused')).toBeInTheDocument();
  });

  it('leaves a ready venue unbadged', async () => {
    setup();
    await screen.findByText('AK-47 | Redline');

    expect(screen.queryByText(/^Venue /)).not.toBeInTheDocument();
  });

  // The regression an account-wide currency invites: one venue's prices rendered in another venue's symbol.
  it('prices each row in its own venue currency', async () => {
    const eur: BuyItemResponse = {
      ...item,
      id: 'buy-2',
      name: 'AWP | Asiimov',
      currency: 'eur',
      basePrice: 20,
      maxPrice: 22
    };
    setup([item, eur]);
    await screen.findByText('AWP | Asiimov');

    expect(screen.getByText('Base $10.00')).toBeInTheDocument();
    expect(screen.getByText('Base €20.00')).toBeInTheDocument();
  });

  it('renders a watch row', async () => {
    setup();

    expect(await screen.findByText('AK-47 | Redline')).toBeInTheDocument();
  });

  it('toggles a watch via the api', async () => {
    const updates = capture('/api/buying/buy-1', 'put', item);
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('switch', { name: /Toggle watching/i }));

    await waitFor(() => expect(updates).toEqual([expect.objectContaining({ name: 'AK-47 | Redline' })]));
  });

  it('adds quantity from the row without opening the dialog', async () => {
    const updates = capture('/api/buying/buy-1', 'put', item);
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: 'One more AK-47 | Redline' }));

    await waitFor(() => expect(updates).toEqual([expect.objectContaining({ quantity: 2, enabled: true })]));
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
  });

  it('puts the row back when the server refuses the new quantity', async () => {
    fail('/api/buying/buy-1', 'nope', 500, 'put');
    setup();
    await screen.findByText('AK-47 | Redline');
    const quantity = screen.getByRole('textbox', { name: 'Quantity of AK-47 | Redline' });

    await userEvent.clear(quantity);
    await userEvent.type(quantity, '4{Enter}');

    await waitFor(() => expect(quantity).toHaveValue('1'));
  });

  it('opens the market link externally', async () => {
    const opened = capture('/api/open-external', 'post');
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: 'Open on market' }));

    await waitFor(() => expect(opened).toHaveLength(1));
  });

  // A venue whose link the user never pasted still has a market URL the app can build - Steam rows arrive that way, and
  // keying the button on marketLink alone left them with no way out to the market.
  it('opens the market url when the row carries no pasted link', async () => {
    const opened = capture('/api/open-external', 'post');
    setup([
      { ...item, marketLink: null, marketUrl: 'https://steamcommunity.com/market/listings/730/AK-47%20%7C%20Redline' }
    ]);
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: 'Open on market' }));

    await waitFor(() =>
      expect(opened).toEqual([{ url: 'https://steamcommunity.com/market/listings/730/AK-47%20%7C%20Redline' }])
    );
  });

  it('opens the add dialog', async () => {
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: /Add item/i }));

    expect(await screen.findByLabelText(/Market item link/i)).toBeInTheDocument();
  });

  it('filters rows by search', async () => {
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.type(screen.getByPlaceholderText(/Search/i), 'zzz');

    await waitFor(() => expect(screen.getByText(/No matches/i)).toBeInTheDocument());
  });

  it('shows the empty state without items', async () => {
    setup([]);

    expect(await screen.findByText(/No watch items yet/i)).toBeInTheDocument();
  });
});
