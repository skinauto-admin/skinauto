import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { ResolvedItemResponse } from '../api/generated/model';
import { renderWithClient } from '../test/renderWithClient';
import { capture, fail, respond } from '../test/http';
import { buyItem, operator } from '../test/fixtures';
import { BuyingPanel } from './BuyingPanel';

const resolved: ResolvedItemResponse = {
  operator: 'tm',
  status: 'ready',
  marketHashName: 'AK-47 | Redline (Field-Tested)',
  variant: null,
  operatorRef: 'cs2',
  group: 'CS2',
  imageUrl: null,
  marketUrl: 'https://market.csgo.com/en/AK-47'
};

beforeEach(() => {
  respond('/api/operators', [operator()]);
  respond('/api/buying/market', {});
});

afterEach(cleanup);

describe('BuyingPanel surfaces API errors in the dialog', () => {
  it('shows the server error when adding a watch item fails, and keeps it in the dialog', async () => {
    respond('/api/buying', []);
    respond('/api/operators/resolve', resolved);
    fail('/api/buying', 'Save your market key first so we can detect your account currency.', 422, 'post');

    renderWithClient(<BuyingPanel />);

    await userEvent.click(await screen.findByRole('button', { name: /Add item/i }));
    await userEvent.type(screen.getByLabelText(/Market item link/i), 'https://market.csgo.com/en/AK-47{Enter}');
    await userEvent.type(await screen.findByLabelText(/^Base price/i), '10');
    await userEvent.type(screen.getByLabelText(/^Max price/i), '12');
    const add = screen.getByRole('button', { name: 'Add 1 item' });
    await waitFor(() => expect(add).toBeEnabled());
    await userEvent.click(add);

    expect(
      (await screen.findAllByText('Save your market key first so we can detect your account currency.')).length
    ).toBeGreaterThan(0);
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('clears all watch items after confirming', async () => {
    respond('/api/buying', [buyItem()]);
    const cleared = capture('/api/buying', 'delete');

    renderWithClient(<BuyingPanel />);

    await userEvent.click(await screen.findByRole('button', { name: 'Clear all' }));
    expect(await screen.findByText('Clear all watch items?')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, clear all' }));

    await waitFor(() => expect(cleared).toHaveLength(1));
  });
});
