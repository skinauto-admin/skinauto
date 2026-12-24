import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { SellItemResponse } from '../api/generated/model';
import { SellItemDialog } from './SellItemDialog';

afterEach(cleanup);

function renderDialog(props: Partial<React.ComponentProps<typeof SellItemDialog>> = {}) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <SellItemDialog open initial={sampleItem} onClose={() => {}} onEdit={() => {}} {...props} />
    </QueryClientProvider>
  );
}

const sampleItem: SellItemResponse = {
  id: '1',
  operator: 'tm',
  ref: 'Cs2',
  group: 'CS2',
  imageUrl: null,
  marketUrl: null,
  name: 'AK-47 | Redline',
  marketHashName: 'AK-47 | Redline (Field-Tested)',
  phase: null,
  marketLink: null,
  currency: 'usd',
  currencyMismatch: false,
  basePrice: 12,
  minPrice: 10,
  capped: true,
  undercut: false,
  priceStep: 0.01,
  quantity: 1,
  enabled: true,
  active: true
};

describe('SellItemDialog', () => {
  it('shows a server error passed via the error prop', () => {
    renderDialog({ error: 'Save your market key first so we can detect your account currency.' });
    expect(screen.getByText(/Save your market key first/i)).toBeInTheDocument();
  });

  // Turning the cap off doesn't clear the floor - it just greys it out, so a batch edit can toggle the cap without
  // anyone re-typing the price. The value is retained and the field is disabled.
  it('disables but keeps the min price when the cap is turned off', async () => {
    renderDialog();
    const minInput = screen.getByLabelText(/^Min price/i) as HTMLInputElement;
    expect(minInput.disabled).toBe(false);

    await userEvent.click(screen.getByRole('checkbox', { name: /Cap at min price/i }));

    expect(minInput.disabled).toBe(true);
    expect(minInput.value).toBe('10');
  });

  // With the cap off the floor is inactive, so the dialog must save even though the (disabled) min is above base -
  // the value is ignored by the engine and coerced to a valid one on submit.
  it('saves with the cap off even when the disabled min is above base', async () => {
    const onEdit = vi.fn();
    renderDialog({ onEdit });
    const minInput = screen.getByLabelText(/^Min price/i);
    await userEvent.clear(minInput);
    await userEvent.type(minInput, '20');
    await userEvent.click(screen.getByRole('checkbox', { name: /Cap at min price/i }));
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(onEdit).toHaveBeenCalledWith(expect.objectContaining({ capped: false, minPrice: sampleItem.basePrice }));
  });

  // Unticking the cap used to write base over the stored floor, so the user's min was gone the moment they turned the
  // cap off - and re-ticking it seeded from the overwritten value with no way back to the number they had chosen.
  it('keeps the configured min price when the cap is turned off', async () => {
    const onEdit = vi.fn();
    renderDialog({ onEdit });
    await userEvent.click(screen.getByRole('checkbox', { name: /Cap at min price/i }));
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(onEdit).toHaveBeenCalledWith(expect.objectContaining({ capped: false, minPrice: sampleItem.minPrice }));
  });

  it('saves the undercut toggle so the ask may pass the base price', async () => {
    const onEdit = vi.fn();
    renderDialog({ onEdit });
    await userEvent.click(screen.getByRole('checkbox', { name: /Undercut competitors/i }));
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(onEdit).toHaveBeenCalledWith(expect.objectContaining({ undercut: true }));
  });

  // Editing an existing rule is where the question "how many do I still have?" actually gets asked, and the picker -
  // the one place that answered it - is not shown in edit mode. The quote the sell list already holds answers it.
  it('says how many copies are held when editing an existing rule', async () => {
    renderDialog({
      quote: {
        lowestAsk: 11,
        myAsk: 12,
        position: 1,
        positionEnd: 1,
        owned: 5,
        locked: 0,
        itemId: 7,
        marketUrl: null,
        bestBid: null
      }
    });

    expect(screen.getByText('You own 5.')).toBeInTheDocument();
  });

  it('shows a validation error when editing with min price above base price', async () => {
    renderDialog();
    const minInput = screen.getByLabelText(/^Min price/i);
    await userEvent.clear(minInput);
    await userEvent.type(minInput, '20');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(screen.getByText('Min price must be between 0.01 and the base price.')).toBeInTheDocument();
  });
});
