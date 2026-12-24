import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { BuyItemResponse, ResolvedItemResponse } from '../api/generated/model';
import { AddBuyItemsDialog } from './AddBuyItemsDialog';
import { buyItem, operator } from '../test/fixtures';
import { capture, fail, hang, respond } from '../test/http';
import { server } from '../test/server';

afterEach(cleanup);

const venue = operator({ balance: 10 });

const ak: ResolvedItemResponse = {
  operator: 'tm',
  status: 'ready',
  marketHashName: 'AK-47 | Redline (Field-Tested)',
  variant: null,
  operatorRef: 'Cs2',
  group: 'CS2',
  imageUrl: 'https://cdn.example/ak.webp',
  marketUrl: 'https://market.csgo.com/en/AK-47'
};

const awp: ResolvedItemResponse = {
  ...ak,
  marketHashName: 'AWP | Asiimov (Field-Tested)',
  marketUrl: 'https://market.csgo.com/en/AWP'
};

const AK_LINK = 'https://market.csgo.com/en/AK-47';
const AWP_LINK = 'https://market.csgo.com/en/AWP';
const prices = { min: 9.5, max: 15, average: 11.25, sales: [] };

function renderDialog({
  status = 'ready',
  existing = [],
  onClose = () => {}
}: { status?: (typeof venue)['status']; existing?: BuyItemResponse[]; onClose?: () => void } = {}) {
  respond('/api/operators', [{ ...venue, status }]);
  respond('/api/buying', existing);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <AddBuyItemsDialog open onClose={onClose} />
    </QueryClientProvider>
  );
}

const linkOf = (request: Request) => new URL(request.url).searchParams.get('link') ?? '';
const refusal = (detail: string) => HttpResponse.json({ title: 'Error', detail }, { status: 422 });

// 204 for a link no venue claims, as the shell answers it.
function resolveByLink(items: Record<string, ResolvedItemResponse | null>) {
  server.use(
    http.get('/api/operators/resolve', ({ request }) => {
      const item = items[linkOf(request)];
      return item ? HttpResponse.json(item) : new HttpResponse(null, { status: 204 });
    })
  );
}

const pricesAnswered = () => respond('/api/buying/item-info', prices);

const box = () => screen.getByLabelText(/Market item link/i);

async function paste(text: string) {
  await userEvent.click(box());
  await userEvent.paste(text);
}

const card = (name: string) => screen.getByRole('region', { name });
const findCard = (name: string) => screen.findByRole('region', { name });
const addButton = () => screen.getByRole('button', { name: /^Add (\d+ )?items?$/ });

describe('AddBuyItemsDialog', () => {
  it('turns a paste into a card and clears the box for the next link', async () => {
    resolveByLink({ [AK_LINK]: ak });
    pricesAnswered();
    renderDialog();

    await paste(AK_LINK);

    expect(await findCard(ak.marketHashName)).toBeInTheDocument();
    expect(box()).toHaveValue('');
  });

  it('shows the card while the link is still loading', async () => {
    hang('/api/operators/resolve');
    renderDialog();

    await paste(AK_LINK);

    expect(within(card(AK_LINK)).getByText('Loading…')).toBeInTheDocument();
    expect(addButton()).toBeDisabled();
  });

  it('takes a column of links pasted at once as one card each', async () => {
    resolveByLink({ [AK_LINK]: ak, [AWP_LINK]: awp });
    pricesAnswered();
    renderDialog();

    await paste(`${AK_LINK}\n${AWP_LINK}\n`);

    expect(await findCard(ak.marketHashName)).toBeInTheDocument();
    expect(await findCard(awp.marketHashName)).toBeInTheDocument();
    expect(addButton()).toHaveTextContent('Add 2 items');
  });

  // A typed link waits for Enter, so the box has to say how it takes input - an untouched box otherwise looks broken.
  it('says to paste the link, or press Enter after typing it', () => {
    renderDialog();

    expect(screen.getByText(/press Enter/)).toBeInTheDocument();
  });

  it('adds a typed link on Enter', async () => {
    resolveByLink({ [AK_LINK]: ak });
    pricesAnswered();
    renderDialog();

    await userEvent.type(box(), `${AK_LINK}{Enter}`);

    expect(await findCard(ak.marketHashName)).toBeInTheDocument();
  });

  // The store's front page, or a site no venue claims, is not an item: it must not turn into a card the user then has to
  // find and delete. It goes back into the box with the reason.
  it('puts a link no venue claims back in the box with the reason, and makes no card', async () => {
    resolveByLink({});
    renderDialog();

    await paste('https://example.com/thing');

    expect(
      await screen.findByText(/No supported market recognises that link. Supported: market.com./)
    ).toBeInTheDocument();
    expect(box()).toHaveValue('https://example.com/thing');
    expect(box()).toHaveAttribute('aria-invalid', 'true');
    expect(screen.queryByRole('region')).not.toBeInTheDocument();
  });

  it('puts a link the venue refuses back in the box with its reason', async () => {
    fail('/api/operators/resolve', 'Could not read an item name from that link.', 422);
    renderDialog();

    await paste('https://market.csgo.com/en/');

    expect(await screen.findByText('Could not read an item name from that link.')).toBeInTheDocument();
    expect(box()).toHaveValue('https://market.csgo.com/en/');
    expect(screen.queryByRole('region')).not.toBeInTheDocument();
  });

  it('keeps the next link the user started typing when an earlier one is refused', async () => {
    let refuse: () => void = () => {};
    server.use(
      http.get(
        '/api/operators/resolve',
        () =>
          new Promise<Response>(
            (resolve) => (refuse = () => resolve(refusal('Could not read an item name from that link.')))
          )
      )
    );
    renderDialog();

    await paste('https://market.csgo.com/en/');
    await userEvent.type(box(), 'https://market');
    refuse();

    expect(await screen.findByText('Could not read an item name from that link.')).toBeInTheDocument();
    expect(box()).toHaveValue('https://market');
  });

  it('names the venue a link belongs to and what it has to spend', async () => {
    resolveByLink({ [AK_LINK]: ak });
    pricesAnswered();
    renderDialog();

    await paste(AK_LINK);

    const akCard = await findCard(ak.marketHashName);
    expect(within(akCard).getByText('market.com')).toBeInTheDocument();
    expect(await within(akCard).findByText('$10.00 available')).toBeInTheDocument();
  });

  it('prefills base = min and max = average from market info', async () => {
    resolveByLink({ [AK_LINK]: ak });
    pricesAnswered();
    renderDialog();

    await paste(AK_LINK);

    const akCard = await findCard(ak.marketHashName);
    expect(await within(akCard).findByDisplayValue('9.50')).toBeInTheDocument();
    expect(within(akCard).getByDisplayValue('11.25')).toBeInTheDocument();
  });

  // market.com prices a dollar account in thousandths, so a cent step would skip past a 0.126 ask instead of undercutting it.
  it("keeps the rarer settings folded away, starting a market.com item at the venue's own tick", async () => {
    resolveByLink({ [AK_LINK]: ak });
    pricesAnswered();
    renderDialog();

    await paste(AK_LINK);
    const akCard = await findCard(ak.marketHashName);
    expect(within(akCard).queryByLabelText(/Price step/i)).not.toBeInTheDocument();

    await userEvent.click(within(akCard).getByRole('button', { name: 'More settings' }));

    expect(within(akCard).getByLabelText(/Price step/i)).toHaveValue(0.001);
    expect(within(akCard).getByRole('checkbox', { name: /Snipe instantly/i })).toBeInTheDocument();
  });

  // The point of the batch: the user keeps working while the slow venue lookups run, rather than waiting on each one.
  it('lets one card be edited while another is still loading', async () => {
    let finishAwp: () => void = () => {};
    server.use(
      http.get('/api/operators/resolve', ({ request }) =>
        linkOf(request) === AK_LINK
          ? HttpResponse.json(ak)
          : new Promise<Response>((resolve) => (finishAwp = () => resolve(HttpResponse.json(awp))))
      )
    );
    pricesAnswered();
    renderDialog();

    await paste(AK_LINK);
    await paste(AWP_LINK);
    const quantity = within(await findCard(ak.marketHashName)).getByLabelText(/^Quantity/i);
    await userEvent.clear(quantity);
    await userEvent.type(quantity, '4');
    expect(addButton()).toBeDisabled();
    finishAwp();

    await waitFor(() => expect(addButton()).toBeEnabled());
    expect(within(card(ak.marketHashName)).getByLabelText(/^Quantity/i)).toHaveValue(4);
  });

  it('saves every card with its own settings and closes', async () => {
    resolveByLink({ [AK_LINK]: ak, [AWP_LINK]: awp });
    pricesAnswered();
    const added = capture('/api/buying', 'post', buyItem());
    const onClose = vi.fn();
    renderDialog({ onClose });

    await paste(`${AK_LINK} ${AWP_LINK}`);
    const quantity = within(await findCard(ak.marketHashName)).getByLabelText(/^Quantity/i);
    await userEvent.clear(quantity);
    await userEvent.type(quantity, '3');
    await waitFor(() => expect(addButton()).toBeEnabled());
    await userEvent.click(addButton());

    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(added).toHaveLength(2);
    expect(added).toContainEqual(expect.objectContaining({ link: AK_LINK, quantity: 3, basePrice: 9.5 }));
    expect(added).toContainEqual(expect.objectContaining({ link: AWP_LINK, quantity: 1, basePrice: 9.5 }));
  });

  it('keeps a card the server refused, with its reason, and drops the ones it saved', async () => {
    resolveByLink({ [AK_LINK]: ak, [AWP_LINK]: awp });
    pricesAnswered();
    server.use(
      http.post('/api/buying', async ({ request }) => {
        const input = (await request.json()) as { link: string };
        return input.link === AWP_LINK ? refusal('Max price is above your balance.') : HttpResponse.json(buyItem());
      })
    );
    const onClose = vi.fn();
    renderDialog({ onClose });

    await paste(`${AK_LINK} ${AWP_LINK}`);
    await waitFor(() => expect(addButton()).toBeEnabled());
    await userEvent.click(addButton());

    expect(await screen.findByText('1 item not added.')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: ak.marketHashName })).not.toBeInTheDocument();
    expect(within(card(awp.marketHashName)).getByText('Max price is above your balance.')).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();
  });

  it('sends nothing while a card has a field to fix, and says so on that card', async () => {
    resolveByLink({ [AK_LINK]: ak });
    respond('/api/buying/item-info', null);
    const added = capture('/api/buying', 'post', buyItem());
    renderDialog();

    await paste(AK_LINK);
    await waitFor(() => expect(addButton()).toBeEnabled());
    await userEvent.click(addButton());

    expect(within(card(ak.marketHashName)).getByText('Base price must be greater than zero.')).toBeInTheDocument();
    expect(screen.getByText('1 item not added.')).toBeInTheDocument();
    expect(added).toHaveLength(0);
  });

  it('removes a card from the batch', async () => {
    resolveByLink({ [AK_LINK]: ak, [AWP_LINK]: awp });
    pricesAnswered();
    renderDialog();

    await paste(`${AK_LINK} ${AWP_LINK}`);
    await userEvent.click(await screen.findByRole('button', { name: `Remove ${ak.marketHashName}` }));

    expect(screen.queryByRole('region', { name: ak.marketHashName })).not.toBeInTheDocument();
    expect(addButton()).toHaveTextContent('Add 1 item');
  });

  // The domain allows several watch items for one market item, so a repeat is flagged rather than refused.
  it('flags a link already on the list and one pasted twice, without blocking them', async () => {
    resolveByLink({ [AK_LINK]: ak, [AWP_LINK]: awp });
    pricesAnswered();
    renderDialog({
      existing: [buyItem({ operator: 'tm', ref: 'Cs2', marketHashName: ak.marketHashName, phase: null })]
    });

    await paste(`${AK_LINK} ${AWP_LINK} ${AWP_LINK}`);

    expect(await screen.findByText('Already on your list')).toBeInTheDocument();
    expect(await screen.findByText('Added twice')).toBeInTheDocument();
    await waitFor(() => expect(addButton()).toBeEnabled());
  });

  // Adding an item to a venue with no credentials would create a row the engine can never act on.
  it('warns on a card whose venue is not set up, and refuses to add it', async () => {
    resolveByLink({ [AK_LINK]: { ...ak, status: 'not_set_up' } });
    pricesAnswered();
    const added = capture('/api/buying', 'post', buyItem());
    renderDialog({ status: 'not_set_up' });

    await paste(AK_LINK);
    expect(
      await within(await findCard(ak.marketHashName)).findByText(/market.com is not set up yet/)
    ).toBeInTheDocument();
    await waitFor(() => expect(addButton()).toBeEnabled());
    await userEvent.click(addButton());

    expect(await screen.findByText('1 item not added.')).toBeInTheDocument();
    expect(added).toHaveLength(0);
  });

  it('has nothing to add until a link is pasted', () => {
    renderDialog();

    expect(addButton()).toBeDisabled();
  });

  // The form is the point: a text selection dragged out of a price field used to land on the backdrop and discard it.
  it('stays open on a backdrop click, and closes on Esc', async () => {
    const onClose = vi.fn();
    renderDialog({ onClose });

    await userEvent.click(screen.getByRole('dialog').parentElement!);
    expect(onClose).not.toHaveBeenCalled();

    await userEvent.keyboard('{Escape}');
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
