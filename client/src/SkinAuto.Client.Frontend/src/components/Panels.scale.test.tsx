import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import type { BuyItemResponse, SellItemResponse } from '../api/generated/model';
import { BuyingPanel } from './BuyingPanel';
import { SellingPanel } from './SellingPanel';
import { buyItem, operator, sellItem } from '../test/fixtures';
import { respond } from '../test/http';

afterEach(cleanup);

// Dozens: past the virtualiser's window (estimateSize 76, overscan 8) so the difference between "rendered" and "on the
// list" actually exists. In jsdom the scroll container has no height, so the window is roughly the overscan.
const COUNT = 40;
const ROW_HEIGHT = 76;

const venue = operator({ balance: 10 });

const buyRow = (index: number): BuyItemResponse =>
  buyItem({
    id: `buy-${index}`,
    ref: 'Cs2',
    marketUrl: `https://market.csgo.com/en/item-${index}`,
    name: `Item ${index}`,
    marketHashName: `Item ${index} (Field-Tested)`,
    marketLink: `https://market.csgo.com/en/item-${index}`,
    // Every other row in euros, so a per-row currency bug cannot hide behind a uniform list.
    currency: index % 2 === 0 ? 'usd' : 'eur',
    basePrice: 10 + index,
    maxPrice: 20 + index
  });

const sellRow = (index: number): SellItemResponse =>
  sellItem({
    id: `sell-${index}`,
    ref: 'Cs2',
    name: `Item ${index}`,
    marketHashName: `Item ${index} (Field-Tested)`,
    basePrice: 50 + index,
    minPrice: 40,
    quantity: 2
  });

function client() {
  return new QueryClient({ defaultOptions: { queries: { retry: false } } });
}

function renderBuying(items: BuyItemResponse[]) {
  respond('/api/buying', items);
  respond('/api/buying/market', {});
  respond('/api/operators', [venue]);
  return render(
    <QueryClientProvider client={client()}>
      <BuyingPanel />
    </QueryClientProvider>
  );
}

function renderSelling(items: SellItemResponse[]) {
  respond('/api/selling', items);
  respond('/api/selling/market', {});
  respond('/api/selling/inventory', []);
  return render(
    <QueryClientProvider client={client()}>
      <SellingPanel />
    </QueryClientProvider>
  );
}

const renderedRows = (container: HTMLElement) => container.querySelectorAll('[data-index]').length;

// The virtualiser measures mounted rows with measureElement, so in jsdom a row's height is whatever jsdom computes rather
// than the 76px estimate. Any assertion on an exact total is therefore brittle; what matters is that the total covers the
// items that are *not* mounted, so the floor is count x estimate.
const spacerPx = (container: HTMLElement) =>
  Number.parseFloat(
    (container.querySelector('[data-index]')?.parentElement as HTMLElement | null)?.style.height ?? '0'
  );

describe('BuyingPanel with dozens of items', () => {
  // The panel must be sized for the whole list even though only a window is in the DOM, otherwise the scrollbar lies and
  // the rows past the window are unreachable.
  it('sizes the scroll area for every item, not just the rendered ones', async () => {
    const { container } = renderBuying(Array.from({ length: COUNT }, (_, i) => buyRow(i)));
    await screen.findByText('Item 0');

    expect(spacerPx(container)).toBeGreaterThanOrEqual(COUNT * ROW_HEIGHT);
  });

  // Guards the virtualiser itself: if it were dropped, all 40 rows would mount and the panel would be slow with a real
  // watchlist. The assertion is deliberately loose - it pins the behaviour, not the exact window size.
  it('renders only a window of rows rather than the whole list', async () => {
    const { container } = renderBuying(Array.from({ length: COUNT }, (_, i) => buyRow(i)));
    await screen.findByText('Item 0');

    expect(renderedRows(container)).toBeLessThan(COUNT);
  });

  // The bug this exists for: filtering the rendered window instead of the list. Item 37 is far past the window, so a
  // search that cannot find it is a search that only ever looked at what was on screen.
  it('finds an item that is far outside the rendered window', async () => {
    renderBuying(Array.from({ length: COUNT }, (_, i) => buyRow(i)));
    await screen.findByText('Item 0');
    expect(screen.queryByText('Item 37')).not.toBeInTheDocument();

    await userEvent.type(screen.getByPlaceholderText(/Search/i), 'Item 37');

    expect(await screen.findByText('Item 37')).toBeInTheDocument();
  });

  it('shrinks the scroll area to the filtered list', async () => {
    const { container } = renderBuying(Array.from({ length: COUNT }, (_, i) => buyRow(i)));
    await screen.findByText('Item 0');
    const full = spacerPx(container);

    await userEvent.type(screen.getByPlaceholderText(/Search/i), 'Item 37');
    await screen.findByText('Item 37');

    await waitFor(() => expect(spacerPx(container)).toBeLessThan(full));
  });

  // Mixed currencies at scale: each visible row must carry its own symbol. An account-wide currency would render one of
  // these two wrong, and with a uniform list the mistake is invisible.
  it('prices each row in its own currency', async () => {
    renderBuying(Array.from({ length: COUNT }, (_, i) => buyRow(i)));
    await screen.findByText('Item 0');

    expect(screen.getByText('Base $10.00')).toBeInTheDocument();
    expect(screen.getByText('Base €11.00')).toBeInTheDocument();
  });

  it('still reports no matches when a large list has none', async () => {
    renderBuying(Array.from({ length: COUNT }, (_, i) => buyRow(i)));
    await screen.findByText('Item 0');

    await userEvent.type(screen.getByPlaceholderText(/Search/i), 'nothing-matches-this');

    expect(await screen.findByText(/No matches/i)).toBeInTheDocument();
  });
});

describe('SellingPanel with dozens of items', () => {
  it('sizes the scroll area for every item, not just the rendered ones', async () => {
    const { container } = renderSelling(Array.from({ length: COUNT }, (_, i) => sellRow(i)));
    await screen.findByText('Item 0');

    expect(spacerPx(container)).toBeGreaterThanOrEqual(COUNT * ROW_HEIGHT);
  });

  it('renders only a window of rows rather than the whole list', async () => {
    const { container } = renderSelling(Array.from({ length: COUNT }, (_, i) => sellRow(i)));
    await screen.findByText('Item 0');

    expect(renderedRows(container)).toBeLessThan(COUNT);
  });

  it('finds an item that is far outside the rendered window', async () => {
    renderSelling(Array.from({ length: COUNT }, (_, i) => sellRow(i)));
    await screen.findByText('Item 0');
    expect(screen.queryByText('Item 37')).not.toBeInTheDocument();

    await userEvent.type(screen.getByPlaceholderText(/Search/i), 'Item 37');

    expect(await screen.findByText('Item 37')).toBeInTheDocument();
  });
});
