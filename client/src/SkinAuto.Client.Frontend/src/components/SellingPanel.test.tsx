import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import type { SellItemResponse, SellQuoteResponse } from '../api/generated/model';
import { SellingPanel } from './SellingPanel';
import { sellItem } from '../test/fixtures';
import { capture, respond } from '../test/http';

afterEach(cleanup);

const item = sellItem({
  id: 'sell-1',
  ref: 'Cs2',
  name: 'AK-47 | Redline',
  marketHashName: 'AK-47 | Redline (Field-Tested)',
  basePrice: 50,
  minPrice: 40,
  quantity: 2
});

function setup(items: SellItemResponse[] = [item], quote: Partial<SellQuoteResponse> = {}) {
  respond('/api/selling', items);
  respond('/api/selling/market', {
    [item.id]: {
      lowestAsk: 45,
      myAsk: 46,
      position: 1,
      positionEnd: 3,
      owned: 2,
      locked: 0,
      itemId: 99,
      marketUrl: null,
      bestBid: null,
      ...quote
    }
  });
  respond('/api/selling/inventory', []);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <SellingPanel />
    </QueryClientProvider>
  );
}

describe('SellingPanel', () => {
  // "2 left" is how many more the bot will sell, not how many exist. Without the owned count beside it there was
  // nowhere in the app to see what a rule still has to work with once it was on the sell list.
  it('shows how many copies are held next to how many are left to sell', async () => {
    setup([item], { owned: 7 });

    expect(await screen.findByText('7 owned')).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: `Quantity of ${item.name}` })).toHaveValue('2');
  });

  // A rule whose copies are all locked lists nothing and is working correctly. This is the one case where silence is
  // indistinguishable from failure, so the row has to say it out loud - and stay looking active while it does.
  it('says a rule is waiting for a lock rather than looking idle', async () => {
    setup([item], { owned: 2, locked: 2 });

    expect(await screen.findByText(/Waiting for lock/)).toBeInTheDocument();
    expect(screen.getByText('Active')).toBeInTheDocument();
  });

  it('counts the waiting copies when only some are locked', async () => {
    setup([item], { owned: 3, locked: 1 });

    expect(await screen.findByText('1 of 3 waiting for lock')).toBeInTheDocument();
  });

  it('says nothing about locks when every copy can be listed', async () => {
    setup();

    await screen.findByText('AK-47 | Redline');
    expect(screen.queryByText(/waiting for lock/i)).not.toBeInTheDocument();
  });

  it('renders listing rows with price info', async () => {
    setup();

    expect(await screen.findByText('AK-47 | Redline')).toBeInTheDocument();
    expect(screen.getByText(/My ask/i)).toBeInTheDocument();
    expect(screen.getByText(/Lowest ask/i)).toBeInTheDocument();
  });

  it('toggles a listing via the api', async () => {
    const updates = capture('/api/selling/sell-1', 'put', item);
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('switch', { name: /Toggle selling/i }));

    await waitFor(() => expect(updates).toEqual([expect.objectContaining({ name: 'AK-47 | Redline' })]));
  });

  it('changes quantity from the row without opening the dialog', async () => {
    const updates = capture('/api/selling/sell-1', 'put', item);
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: 'One fewer AK-47 | Redline' }));

    await waitFor(() => expect(updates).toEqual([expect.objectContaining({ quantity: 1 })]));
  });

  it('opens the add dialog to the inventory picker', async () => {
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: /List item/i }));

    expect(await screen.findByText('Pick items from your inventory')).toBeInTheDocument();
  });

  it('filters rows by search', async () => {
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.type(screen.getByPlaceholderText(/Search/i), 'zzz');

    await waitFor(() => expect(screen.getByText(/No matches/i)).toBeInTheDocument());
  });

  it('shows the empty state without listings', async () => {
    setup([]);

    expect(await screen.findByText(/No listings yet/i)).toBeInTheDocument();
  });

  it('clears all listings after confirming', async () => {
    const cleared = capture('/api/selling', 'delete');
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: 'Clear all' }));
    expect(await screen.findByText('Clear all listings?')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Yes, clear all' }));

    await waitFor(() => expect(cleared).toHaveLength(1));
  });

  it('does not clear when the confirm is dismissed', async () => {
    const cleared = capture('/api/selling', 'delete');
    setup();
    await screen.findByText('AK-47 | Redline');

    await userEvent.click(screen.getByRole('button', { name: 'Clear all' }));
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    expect(screen.queryByText('Clear all listings?')).not.toBeInTheDocument();
    expect(cleared).toHaveLength(0);
  });
});
