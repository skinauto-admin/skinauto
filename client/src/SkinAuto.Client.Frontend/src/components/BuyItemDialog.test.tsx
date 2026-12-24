import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { BuyItemResponse } from '../api/generated/model';
import { BuyItemDialog } from './BuyItemDialog';
import { operator } from '../test/fixtures';
import { respond } from '../test/http';

afterEach(cleanup);

const venue = operator({ balance: 10 });

function renderDialog(
  props: Partial<React.ComponentProps<typeof BuyItemDialog>> = {},
  status: (typeof venue)['status'] = 'ready'
) {
  respond('/api/operators', [{ ...venue, status }]);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <BuyItemDialog open initial={sampleItem} onClose={() => {}} onEdit={() => {}} {...props} />
    </QueryClientProvider>
  );
}

const sampleItem: BuyItemResponse = {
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
  basePrice: 10,
  maxPrice: 12,
  capped: true,
  undercut: true,
  priceStep: 0.01,
  quantity: 1,
  snipeEnabled: false,
  snipePrice: 10,
  enabled: true,
  active: true,
  suppressed: false
};

describe('BuyItemDialog price step', () => {
  it('keeps the step an existing item was saved with', async () => {
    renderDialog();

    await screen.findByLabelText(/Price step/i);
    expect(screen.getByLabelText(/Price step/i)).toHaveValue(0.01);
  });
});

describe('BuyItemDialog error display', () => {
  it('shows a server error passed via the error prop', () => {
    renderDialog({ error: 'Save your market key first so we can detect your account currency.' });
    expect(screen.getByText(/Save your market key first/i)).toBeInTheDocument();
  });

  it('shows a validation error when editing with max price below base price', async () => {
    renderDialog();
    const maxInput = screen.getByLabelText(/^Max price/i);
    await userEvent.clear(maxInput);
    await userEvent.type(maxInput, '5');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(screen.getByText('Max price must be at least the base price.')).toBeInTheDocument();
  });

  // Unticking the cap used to write base over the stored ceiling, losing the number the user had chosen and silently
  // changing how the order bids if the cap was ever turned back on.
  it('keeps the configured max price when the cap is turned off', async () => {
    const onEdit = vi.fn();
    renderDialog({ onEdit });
    await userEvent.click(screen.getByRole('checkbox', { name: /Cap at max price/i }));
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(onEdit).toHaveBeenCalledWith(expect.objectContaining({ capped: false, maxPrice: sampleItem.maxPrice }));
  });

  // The cap toggle greys the ceiling rather than clearing it, so a batch edit can flip it without re-typing.
  it('disables but keeps the max price when the cap is turned off', async () => {
    renderDialog();
    const maxInput = screen.getByLabelText(/^Max price/i) as HTMLInputElement;
    expect(maxInput.disabled).toBe(false);

    await userEvent.click(screen.getByRole('checkbox', { name: /Cap at max price/i }));

    expect(maxInput.disabled).toBe(true);
    expect(maxInput.value).toBe('12');
  });

  // The form is the point: a text selection dragged out of a price field used to land on the backdrop and discard it.
  it('keeps the form open on a backdrop click, and closes on Esc', async () => {
    const onClose = vi.fn();
    renderDialog({ onClose });

    await userEvent.click(screen.getByRole('dialog').parentElement!);
    expect(onClose).not.toHaveBeenCalled();

    await userEvent.keyboard('{Escape}');
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
