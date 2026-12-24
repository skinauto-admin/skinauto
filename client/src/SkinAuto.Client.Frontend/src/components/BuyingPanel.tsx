import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useVirtualizer } from '@tanstack/react-virtual';
import { useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  getGetBuyingQueryKey,
  postOpenExternal,
  putBuyingId,
  useDeleteBuying,
  useDeleteBuyingId,
  useGetBuying,
  useGetBuyingMarket,
  usePutBuyingId
} from '../api/generated/buying/buying';
import type { BuyItemResponse, UpdateBuyItemRequest } from '../api/generated/model';
import { formatMoney } from '../money';
import { useOperators } from '../operators';
import { OperatorChip, OperatorRowBadge } from './operators/OperatorChip';
import { AddBuyItemsDialog } from './AddBuyItemsDialog';
import { BuyItemDialog } from './BuyItemDialog';
import { IconExternalLink, IconEye, IconPencil, IconPlus, IconTrash } from './icons';
import { Button } from './ui/Button';
import { Panel } from './ui/Card';
import { ListActions } from './lists/ListActions';
import { QuantityStepper } from './lists/QuantityStepper';
import { ConfirmDialog } from './ui/ConfirmDialog';
import { EmptyState } from './ui/EmptyState';
import { LoadError } from './ui/LoadError';
import { Spinner } from './ui/Spinner';
import { Input } from './ui/Field';
import { ItemThumb } from './ui/ItemThumb';
import { Switch } from './ui/Switch';
import { PUSH_FALLBACK_MS } from '../realtime';

export function BuyingPanel() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const operators = useOperators();
  const buyItems = useGetBuying({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const market = useGetBuyingMarket({ query: { refetchInterval: 30000 } });

  const [dialogOpen, setDialogOpen] = useState(false);
  const [adding, setAdding] = useState(false);
  const [editing, setEditing] = useState<BuyItemResponse | undefined>();
  const [search, setSearch] = useState('');
  const [confirmClear, setConfirmClear] = useState(false);

  const invalidate = () => queryClient.invalidateQueries({ queryKey: getGetBuyingQueryKey() });

  const clear = useDeleteBuying({
    mutation: {
      onSuccess: () => {
        setConfirmClear(false);
        return invalidate();
      }
    }
  });

  const update = usePutBuyingId({
    mutation: {
      onSuccess: () => {
        setDialogOpen(false);
        return invalidate();
      }
    }
  });

  const remove = useDeleteBuyingId({ mutation: { onSuccess: invalidate } });

  const openMarket = (url: string) => void postOpenExternal({ url }).catch(() => {});

  const openAdd = () => setAdding(true);

  const openEdit = (item: BuyItemResponse) => {
    update.reset();
    setEditing(item);
    setDialogOpen(true);
  };

  // One optimistic write for the row's own controls - the switch and the quantity stepper - so either shows at once and
  // rolls back if the server refuses it.
  const patch = useMutation({
    mutationKey: ['patch-watch'],
    mutationFn: async ({ id }: { id: string; change: (item: BuyItemResponse) => Partial<BuyItemResponse> }) => {
      const item = queryClient.getQueryData<BuyItemResponse[]>(getGetBuyingQueryKey())?.find((w) => w.id === id);
      if (!item) return;
      await putBuyingId(id, {
        name: item.name,
        basePrice: item.basePrice,
        maxPrice: item.maxPrice,
        capped: item.capped,
        undercut: item.undercut,
        priceStep: item.priceStep,
        quantity: item.quantity,
        snipeEnabled: item.snipeEnabled,
        snipePrice: item.snipePrice,
        enabled: item.enabled
      });
    },
    onMutate: async ({ id, change }) => {
      await queryClient.cancelQueries({ queryKey: getGetBuyingQueryKey() });
      const prev = queryClient.getQueryData<BuyItemResponse[]>(getGetBuyingQueryKey());
      queryClient.setQueryData<BuyItemResponse[]>(getGetBuyingQueryKey(), (old) =>
        old?.map((w) => (w.id === id ? { ...w, ...change(w) } : w))
      );
      return { prev };
    },
    onError: (_error, _id, context) => {
      if (context?.prev) queryClient.setQueryData(getGetBuyingQueryKey(), context.prev);
    },
    onSettled: () => {
      if (queryClient.isMutating({ mutationKey: ['patch-watch'] }) === 1) {
        void queryClient.invalidateQueries({ queryKey: getGetBuyingQueryKey() });
      }
    }
  });

  const all = useMemo(() => buyItems.data ?? [], [buyItems.data]);
  const items = useMemo(() => {
    const q = search.trim().toLowerCase();
    return q.length === 0
      ? all
      : all.filter((i) => `${i.name} ${i.marketHashName} ${i.phase ?? ''}`.toLowerCase().includes(q));
  }, [all, search]);
  const error = update.error as Error | null;

  const scrollRef = useRef<HTMLDivElement>(null);
  // TanStack Virtual returns non-memoizable functions by design; the React Compiler can't optimize it, which is
  // expected and harmless here (we don't pass the virtualizer's functions into other memoized components).
  // eslint-disable-next-line react-hooks/incompatible-library
  const rowVirtualizer = useVirtualizer({
    count: items.length,
    getScrollElement: () => scrollRef.current,
    estimateSize: () => 76,
    getItemKey: (index) => items[index].id,
    overscan: 8
  });

  return (
    <Panel
      title={t('dashboard.buying.title')}
      icon={<IconEye className="h-4 w-4" />}
      className="min-h-0 flex-1"
      bodyClassName="flex min-h-0 flex-1 flex-col p-0"
      action={
        <div className="flex items-center gap-2">
          <ListActions list="buying" empty={all.length === 0} onClear={() => setConfirmClear(true)} />
          <Button variant="secondary" size="sm" onClick={openAdd}>
            <IconPlus className="h-4 w-4" />
            {t('dashboard.buying.add')}
          </Button>
        </div>
      }
    >
      {all.length > 0 && (
        <div className="shrink-0 border-b border-border px-5 py-3">
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('buying.searchPlaceholder')}
          />
        </div>
      )}
      {buyItems.isPending ? (
        <div className="flex justify-center py-6">
          <Spinner className="h-5 w-5" />
        </div>
      ) : buyItems.isError && !buyItems.data ? (
        <LoadError error={buyItems.error} onRetry={() => buyItems.refetch()} />
      ) : items.length === 0 ? (
        <EmptyState
          icon={<IconEye className="h-5 w-5" />}
          title={all.length === 0 ? t('dashboard.buying.emptyTitle') : t('buying.noResultsTitle')}
          description={all.length === 0 ? t('dashboard.buying.emptyBody') : t('buying.noResultsBody')}
        />
      ) : (
        <div ref={scrollRef} className="min-h-0 flex-1 overflow-y-auto">
          <div style={{ height: `${rowVirtualizer.getTotalSize()}px`, position: 'relative' }}>
            {rowVirtualizer.getVirtualItems().map((virtualRow) => {
              const item = items[virtualRow.index];
              return (
                <div
                  key={item.id}
                  data-index={virtualRow.index}
                  ref={rowVirtualizer.measureElement}
                  className="absolute left-0 top-0 flex w-full items-center gap-3 border-b border-border px-5 py-3"
                  style={{ transform: `translateY(${virtualRow.start}px)` }}
                >
                  <ItemThumb src={item.imageUrl} hashName={item.marketHashName} size={40} />
                  <div className="min-w-0 flex-1">
                    <div className="flex min-w-0 items-center gap-1.5">
                      <p className="truncate text-sm font-medium text-ink">{item.name}</p>
                      {(item.marketLink ?? item.marketUrl) && (
                        <button
                          type="button"
                          onClick={() => openMarket(item.marketLink ?? item.marketUrl!)}
                          title={t('buying.row.openMarket')}
                          aria-label={t('buying.row.openMarket')}
                          className="shrink-0 text-muted transition-colors hover:text-primary"
                        >
                          <IconExternalLink className="h-3.5 w-3.5" />
                        </button>
                      )}
                    </div>
                    <div className="mt-1 flex flex-wrap items-center gap-1.5">
                      <OperatorChip operator={item.operator} group={item.group} />
                      <OperatorRowBadge operator={item.operator} operators={operators} />
                      {item.phase && (
                        <span className="rounded bg-accent-soft px-1.5 py-0.5 text-[10px] font-medium uppercase tracking-wide text-accent">
                          {item.phase}
                        </span>
                      )}
                      {item.currencyMismatch && (
                        <span className="rounded bg-warning-soft px-1.5 py-0.5 text-[10px] font-medium uppercase tracking-wide text-warning">
                          {t('buying.row.currencyMismatch')}
                        </span>
                      )}
                      {item.enabled && (
                        <span
                          className={`inline-flex items-center gap-1 rounded px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide ${item.active ? 'bg-primary-soft text-primary' : 'bg-warning-soft text-warning'}`}
                          title={
                            item.active
                              ? t('buying.row.activeHint')
                              : item.suppressed
                                ? t('buying.row.suppressedHint')
                                : t('buying.row.inactiveHint')
                          }
                        >
                          <span className={`h-1.5 w-1.5 rounded-full ${item.active ? 'bg-primary' : 'bg-warning'}`} />
                          {item.active
                            ? t('buying.row.active')
                            : item.suppressed
                              ? t('buying.row.suppressed')
                              : t('buying.row.inactive')}
                        </span>
                      )}
                      <QuantityStepper
                        name={item.name}
                        value={item.quantity}
                        title={t('buying.row.remainingHint')}
                        onCommit={(quantity) => patch.mutate({ id: item.id, change: () => ({ quantity }) })}
                      />
                      {market.data?.[item.id]?.position != null && (
                        <span
                          className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums"
                          title={t('buying.row.positionHint')}
                        >
                          {t('buying.row.position', { position: market.data[item.id].position! })}
                        </span>
                      )}
                    </div>
                    {item.name !== item.marketHashName && (
                      <p className="mt-0.5 truncate font-mono text-xs text-muted">{item.marketHashName}</p>
                    )}
                  </div>
                  <div className="hidden shrink-0 whitespace-nowrap text-right text-xs text-muted sm:block">
                    {market.data?.[item.id]?.price != null && (
                      <p className="font-medium text-ink">
                        {t('buying.row.price', { price: formatMoney(market.data[item.id].price!, item.currency) })}
                      </p>
                    )}
                    <p>{t('buying.row.base', { price: formatMoney(item.basePrice, item.currency) })}</p>
                    <p>{t('buying.row.max', { price: formatMoney(item.maxPrice, item.currency) })}</p>
                    {market.data?.[item.id]?.myBid != null && (
                      <p className="font-medium text-accent">
                        {t('buying.row.myBid', { price: formatMoney(market.data[item.id].myBid!, item.currency) })}
                      </p>
                    )}
                    {market.data?.[item.id]?.bid != null ? (
                      <p className="text-primary">
                        {t('buying.row.topBid', { price: formatMoney(market.data[item.id].bid!, item.currency) })}
                      </p>
                    ) : (
                      !item.capped && <p className="text-warning">{t('buying.row.uncapped')}</p>
                    )}
                  </div>
                  <Switch
                    checked={item.enabled}
                    onChange={() => patch.mutate({ id: item.id, change: (w) => ({ enabled: !w.enabled }) })}
                    title={t('buying.row.toggle')}
                    ariaLabel={t('buying.row.toggle')}
                    label={
                      <span className="hidden sm:inline">
                        {item.enabled ? t('buying.row.enabled') : t('buying.row.paused')}
                      </span>
                    }
                  />
                  <div className="flex items-center gap-1">
                    <Button
                      variant="ghost"
                      size="xs"
                      className="px-2"
                      aria-label={t('common.editItem', { name: item.name })}
                      onClick={() => openEdit(item)}
                    >
                      <IconPencil className="h-4 w-4" />
                    </Button>
                    <Button
                      variant="ghost"
                      size="xs"
                      className="px-2 text-danger"
                      aria-label={t('common.removeItem', { name: item.name })}
                      onClick={() => remove.mutate({ id: item.id })}
                      disabled={remove.isPending}
                    >
                      <IconTrash className="h-4 w-4" />
                    </Button>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      )}

      <BuyItemDialog
        open={dialogOpen}
        initial={editing}
        quote={editing ? (market.data?.[editing.id] ?? null) : null}
        pending={update.isPending}
        error={error?.message}
        onClose={() => setDialogOpen(false)}
        onEdit={(input: UpdateBuyItemRequest) => editing && update.mutate({ id: editing.id, data: input })}
      />

      <AddBuyItemsDialog open={adding} onClose={() => setAdding(false)} />

      <ConfirmDialog
        open={confirmClear}
        title={t('dashboard.buying.clearConfirmTitle')}
        body={t('dashboard.buying.clearConfirmBody')}
        confirmLabel={t('dashboard.buying.clearConfirm')}
        pending={clear.isPending}
        onConfirm={() => clear.mutate()}
        onClose={() => setConfirmClear(false)}
      />
    </Panel>
  );
}
