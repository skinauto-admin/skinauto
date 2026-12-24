import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { InventoryGroupResponse, SellItemResponse } from '../api/generated/model';
import { AddSellItemsDialog } from './AddSellItemsDialog';
import { operator, sellItem } from '../test/fixtures';
import { capture, respond } from '../test/http';
import { server } from '../test/server';

afterEach(cleanup);

const group = (overrides: Partial<InventoryGroupResponse>): InventoryGroupResponse => ({
  operator: 'tm',
  ref: 'Cs2',
  group: 'CS2',
  marketHashName: 'AK-47 | Redline',
  count: 3,
  locked: 0,
  imageUrl: null,
  marketUrl: null,
  ...overrides
});

const ak = group({});
const awp = group({ marketHashName: 'AWP | Asiimov', count: 1 });

function renderDialog({
  inventory = [ak, awp],
  listed = [],
  onClose = () => {}
}: { inventory?: InventoryGroupResponse[]; listed?: SellItemResponse[]; onClose?: () => void } = {}) {
  respond('/api/operators', [operator()]);
  // Each inventory read's query, so a test can tell the overview, the venue refresh and the forced re-read apart.
  const inventoryReads: Record<string, string>[] = [];
  server.use(
    http.get('/api/selling/inventory', ({ request }) => {
      inventoryReads.push(Object.fromEntries(new URL(request.url).searchParams));
      return HttpResponse.json(inventory);
    })
  );
  respond('/api/selling', listed);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queryClient}>
      <AddSellItemsDialog open onClose={onClose} />
    </QueryClientProvider>
  );
  return { inventoryReads };
}

const card = (name: string) => screen.getByRole('region', { name });
const addButton = () => screen.getByRole('button', { name: /^Add (\d+ )?items?$/ });
const nextButton = () => screen.getByRole('button', { name: /^Next(: \d+ items?)?$/ });

describe('AddSellItemsDialog', () => {
  it('shows the inventory picker first', async () => {
    renderDialog();

    expect(await screen.findByRole('checkbox', { name: 'AK-47 | Redline' })).toBeInTheDocument();
    expect(nextButton()).toBeDisabled();
  });

  it('adds every ticked item, each with the market prefill', async () => {
    respond('/api/buying/item-info', { min: 9.5, max: 15, average: 11.25, sales: [] });
    const added = capture('/api/selling', 'post', sellItem());
    const onClose = vi.fn();
    renderDialog({ onClose });

    await userEvent.click(await screen.findByRole('checkbox', { name: 'AK-47 | Redline' }));
    await userEvent.click(screen.getByRole('checkbox', { name: 'AWP | Asiimov' }));
    await userEvent.click(nextButton());
    expect(await within(card('AK-47 | Redline')).findByDisplayValue('15.00')).toBeInTheDocument();
    await waitFor(() => expect(addButton()).toBeEnabled());
    expect(addButton()).toHaveTextContent('Add 2 items');
    await userEvent.click(addButton());

    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(added).toHaveLength(2);
    expect(added).toContainEqual(
      expect.objectContaining({ marketHashName: 'AK-47 | Redline', operator: 'tm', basePrice: 15, minPrice: 11.25 })
    );
    expect(added).toContainEqual(expect.objectContaining({ marketHashName: 'AWP | Asiimov' }));
  });

  it('unticking an item takes it back out of the batch', async () => {
    respond('/api/buying/item-info', null);
    renderDialog();

    const box = await screen.findByRole('checkbox', { name: 'AK-47 | Redline' });
    await userEvent.click(box);
    await userEvent.click(box);

    expect(box).not.toBeChecked();
    expect(nextButton()).toBeDisabled();
  });

  it('goes back for more without losing what was edited', async () => {
    respond('/api/buying/item-info', { min: 9.5, max: 15, average: 11.25, sales: [] });
    renderDialog();

    await userEvent.click(await screen.findByRole('checkbox', { name: 'AK-47 | Redline' }));
    await userEvent.click(nextButton());
    const quantity = within(card('AK-47 | Redline')).getByLabelText(/^Quantity/i);
    await userEvent.clear(quantity);
    await userEvent.type(quantity, '2');

    await userEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(screen.getByRole('checkbox', { name: 'AK-47 | Redline' })).toBeChecked();
    await userEvent.click(screen.getByRole('checkbox', { name: 'AWP | Asiimov' }));
    await userEvent.click(nextButton());

    expect(within(card('AK-47 | Redline')).getByLabelText(/^Quantity/i)).toHaveValue(2);
    expect(card('AWP | Asiimov')).toBeInTheDocument();
  });

  it('returns to the picker when the last card is removed', async () => {
    respond('/api/buying/item-info', null);
    renderDialog();

    await userEvent.click(await screen.findByRole('checkbox', { name: 'AK-47 | Redline' }));
    await userEvent.click(nextButton());
    await userEvent.click(screen.getByRole('button', { name: 'Remove AK-47 | Redline' }));

    expect(screen.getByRole('checkbox', { name: 'AK-47 | Redline' })).not.toBeChecked();
    expect(nextButton()).toBeDisabled();
  });

  it("starts a new market.com listing at the venue's own tick", async () => {
    respond('/api/buying/item-info', null);
    renderDialog();

    await userEvent.click(await screen.findByRole('checkbox', { name: 'AK-47 | Redline' }));
    await userEvent.click(nextButton());
    await userEvent.click(within(card('AK-47 | Redline')).getByRole('button', { name: 'More settings' }));

    expect(within(card('AK-47 | Redline')).getByLabelText(/Price step/i)).toHaveValue(0.001);
  });

  // The picked inventory item carries its venue URL, so "Open market" is offered when adding too - not only when editing.
  it('offers Open market for a picked item', async () => {
    respond('/api/buying/item-info', null);
    renderDialog({ inventory: [group({ marketUrl: 'https://market.csgo.com/en/AK-47' })] });

    await userEvent.click(await screen.findByRole('checkbox', { name: 'AK-47 | Redline' }));
    await userEvent.click(nextButton());

    expect(within(card('AK-47 | Redline')).getByRole('button', { name: /Open on market/i })).toBeInTheDocument();
  });

  it('keeps a card the server refused, with its reason', async () => {
    respond('/api/buying/item-info', { min: 9.5, max: 15, average: 11.25, sales: [] });
    server.use(
      http.post('/api/selling', async ({ request }) => {
        const input = (await request.json()) as { marketHashName: string };
        return input.marketHashName === 'AWP | Asiimov'
          ? HttpResponse.json({ title: 'Error', detail: 'That item is trade-locked.' }, { status: 422 })
          : HttpResponse.json(sellItem());
      })
    );
    const onClose = vi.fn();
    renderDialog({ onClose });

    await userEvent.click(await screen.findByRole('checkbox', { name: 'AK-47 | Redline' }));
    await userEvent.click(screen.getByRole('checkbox', { name: 'AWP | Asiimov' }));
    await userEvent.click(nextButton());
    await waitFor(() => expect(addButton()).toBeEnabled());
    await userEvent.click(addButton());

    expect(await screen.findByText('1 item not added.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'AK-47 | Redline' })).not.toBeInTheDocument();
    expect(within(card('AWP | Asiimov')).getByText('That item is trade-locked.')).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();
  });

  // One venue at a time, because a listing belongs to exactly one market: the tabs are radios, not checkboxes, and the
  // list shows only the selected venue's copies. Mixing them is how a market.com copy gets mistaken for the Steam one.
  it('filters the picker to one market at a time', async () => {
    renderDialog({
      inventory: [ak, group({ operator: 'steam', ref: '730', marketHashName: 'M4A4 | Howl', count: 1 })]
    });

    const tabs = await screen.findAllByRole('radio');
    expect(tabs).toHaveLength(2);
    expect(tabs.filter((tab) => tab.getAttribute('aria-checked') === 'true')).toHaveLength(1);
    expect(await screen.findByText('AK-47 | Redline')).toBeInTheDocument();
    expect(screen.queryByText('M4A4 | Howl')).not.toBeInTheDocument();

    await userEvent.click(tabs[1]);

    expect(await screen.findByText('M4A4 | Howl')).toBeInTheDocument();
    expect(screen.queryByText('AK-47 | Redline')).not.toBeInTheDocument();
  });

  it('filters the picker by game when the market holds more than one', async () => {
    renderDialog({ inventory: [ak, group({ ref: 'Dota2', group: 'Dota 2', marketHashName: 'Arcana', count: 1 })] });

    const filter = await screen.findByRole('radiogroup', { name: 'Game' });
    expect(within(filter).getByRole('radio', { name: /All games/ })).toHaveAttribute('aria-checked', 'true');
    expect(await screen.findByText('Arcana')).toBeInTheDocument();

    await userEvent.click(within(filter).getByRole('radio', { name: /Dota 2/ }));

    expect(screen.getByText('Arcana')).toBeInTheDocument();
    expect(screen.queryByText('AK-47 | Redline')).not.toBeInTheDocument();
  });

  it('shows no game filter when the market holds one game', async () => {
    renderDialog({ inventory: [ak] });

    expect(await screen.findByText('AK-47 | Redline')).toBeInTheDocument();
    expect(screen.queryByRole('radiogroup', { name: 'Game' })).not.toBeInTheDocument();
  });

  // Offering a copy that is already on the sell list and then refusing it makes the user discover the rule by hitting it.
  it('leaves out inventory that is already on the sell list', async () => {
    renderDialog({
      inventory: [ak, group({ marketHashName: 'M4A4 | Howl', count: 1 })],
      listed: [sellItem({ operator: 'tm', ref: 'Cs2', marketHashName: 'AK-47 | Redline' })]
    });

    expect(await screen.findByText('M4A4 | Howl')).toBeInTheDocument();
    expect(screen.queryByText('AK-47 | Redline')).not.toBeInTheDocument();
  });

  // market.com serves a cached mirror that would otherwise hide a just-deposited item, so opening refreshes the venue.
  it('refreshes the selected venue on open', async () => {
    const { inventoryReads } = renderDialog();

    await screen.findByText('AK-47 | Redline');
    await waitFor(() => expect(inventoryReads).toContainEqual({ operator: 'tm', refresh: 'true' }));
  });

  // force=true is what skips the server's re-read throttle for a user who just deposited an item.
  it('forces a re-read when the refresh button is clicked', async () => {
    const { inventoryReads } = renderDialog();

    await screen.findByText('AK-47 | Redline');
    await userEvent.click(screen.getByRole('button', { name: /Refresh/i }));

    await waitFor(() => expect(inventoryReads).toContainEqual({ operator: 'tm', refresh: 'true', force: 'true' }));
  });
});
