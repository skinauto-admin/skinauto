import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useVirtualizer } from '@tanstack/react-virtual';
import { useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { postOpenExternal } from '../api/generated/buying/buying';
import type { SellItemResponse, UpdateSellItemRequest } from '../api/generated/model';
import {
  getGetSellingQueryKey,
  putSellingId,
  useDeleteSelling,
  useDeleteSellingId,
  useGetSelling,
  useGetSellingMarket,
  usePutSellingId
} from '../api/generated/selling/selling';
import { formatMoney } from '../money';
import { useOperators } from '../operators';
import { OperatorChip, OperatorRowBadge } from './operators/OperatorChip';
import { AddSellItemsDialog } from './AddSellItemsDialog';
import { SellItemDialog } from './SellItemDialog';
import { IconExternalLink, IconPencil, IconPlus, IconTag, IconTrash } from './icons';
import { Button } from './ui/Button';
import { Panel } from './ui/Card';
import { ListActions } from './lists/ListActions';
import { QuantityStepper } from './lists/QuantityStepper';
import { ConfirmDialog } from './ui/ConfirmDialog';
import { EmptyState } from './ui/EmptyState';
import { LoadError } from './ui/LoadError';
import { Spinner } from './ui/Spinner';
import { Input, Select } from './ui/Field';
import { ItemThumb } from './ui/ItemThumb';
import { Switch } from './ui/Switch';
import { PUSH_FALLBACK_MS } from '../realtime';

type SellReason = 'active' | 'paused' | 'soldOut' | 'noInventory';

function sellReason(item: SellItemResponse, owned: number | undefined): SellReason {
  if (!item.enabled) return 'paused';
  if (item.quantity === 0) return 'soldOut';
  if ((owned ?? 0) === 0) return 'noInventory';
  return 'active';
}

export function SellingPanel() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const operators = useOperators();
  const selling = useGetSelling({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const market = useGetSellingMarket({ query: { refetchInterval: 30000 } });

  const [dialogOpen, setDialogOpen] = useState(false);
  const [adding, setAdding] = useState(false);
  const [editing, setEditing] = useState<SellItemResponse | undefined>();
  const [search, setSearch] = useState('');
  const [groupFilter, setGroupFilter] = useState('all');
  const [confirmClear, setConfirmClear] = useState(false);

  const invalidate = () => queryClient.invalidateQueries({ queryKey: getGetSellingQueryKey() });

  const clear = useDeleteSelling({
    mutation: {
      onSuccess: () => {
        setConfirmClear(false);
        return invalidate();
      }
    }
  });

  const update = usePutSellingId({
    mutation: {
      onSuccess: () => {
        setDialogOpen(false);
        return invalidate();
      }
    }
  });

  const remove = useDeleteSellingId({ mutation: { onSuccess: invalidate } });

  const openMarket = (url: string) => void postOpenExternal({ url }).catch(() => {});

  const openAdd = () => setAdding(true);

  const openEdit = (item: SellItemResponse) => {
    update.reset();
    setEditing(item);
    setDialogOpen(true);
  };

  // One optimistic write for the row's own controls - the switch and the quantity stepper - so either shows at once and
  // rolls back if the server refuses it.
  const patch = useMutation({
    mutationKey: ['patch-sell'],
    mutationFn: async ({ id }: { id: string; change: (item: SellItemResponse) => Partial<SellItemResponse> }) => {
      const item = queryClient.getQueryData<SellItemResponse[]>(getGetSellingQueryKey())?.find((s) => s.id === id);
      if (!item) return;
      await putSellingId(id, {
        name: item.name,
        basePrice: item.basePrice,
        minPrice: item.minPrice,
        capped: item.capped,
        undercut: item.undercut,
        priceStep: item.priceStep,
        quantity: item.quantity,
        enabled: item.enabled
      });
    },
    onMutate: async ({ id, change }) => {
      await queryClient.cancelQueries({ queryKey: getGetSellingQueryKey() });
      const prev = queryClient.getQueryData<SellItemResponse[]>(getGetSellingQueryKey());
      queryClient.setQueryData<SellItemResponse[]>(getGetSellingQueryKey(), (old) =>
        old?.map((s) => (s.id === id ? { ...s, ...change(s) } : s))
      );
      return { prev };
    },
    onError: (_error, _id, context) => {
      if (context?.prev) queryClient.setQueryData(getGetSellingQueryKey(), context.prev);
    },
    onSettled: () => {
      if (queryClient.isMutating({ mutationKey: ['patch-sell'] }) === 1) {
        void queryClient.invalidateQueries({ queryKey: getGetSellingQueryKey() });
      }
    }
  });

  const all = useMemo(() => selling.data ?? [], [selling.data]);
  const groups = useMemo(() => [...new Set(all.map((i) => i.group).filter((g): g is string => g != null))], [all]);
  const items = useMemo(() => {
    const q = search.trim().toLowerCase();
    return all.filter(
      (i) =>
        (groupFilter === 'all' || i.group === groupFilter) &&
        (q.length === 0 || `${i.name} ${i.marketHashName} ${i.phase ?? ''}`.toLowerCase().includes(q))
    );
  }, [all, search, groupFilter]);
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
      title={t('selling.panel.title')}
      icon={<IconTag className="h-4 w-4" />}
      className="min-h-0 flex-1"
      bodyClassName="flex min-h-0 flex-1 flex-col p-0"
      action={
        <div className="flex items-center gap-2">
          <ListActions list="selling" empty={all.length === 0} onClear={() => setConfirmClear(true)} />
          <Button variant="secondary" size="sm" onClick={openAdd}>
            <IconPlus className="h-4 w-4" />
            {t('selling.panel.add')}
          </Button>
        </div>
      }
    >
      {all.length > 0 && (
        <div className="flex shrink-0 gap-2 border-b border-border px-5 py-3">
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('selling.searchPlaceholder')}
          />
          {groups.length > 1 && (
            <Select className="w-40 shrink-0" value={groupFilter} onChange={(e) => setGroupFilter(e.target.value)}>
              <option value="all">{t('selling.allGroups')}</option>
              {groups.map((g) => (
                <option key={g} value={g}>
                  {g}
                </option>
              ))}
            </Select>
          )}
        </div>
      )}
      {selling.isPending ? (
        <div className="flex justify-center py-6">
          <Spinner className="h-5 w-5" />
        </div>
      ) : selling.isError && !selling.data ? (
        <LoadError error={selling.error} onRetry={() => selling.refetch()} />
      ) : items.length === 0 ? (
        <EmptyState
          icon={<IconTag className="h-5 w-5" />}
          title={all.length === 0 ? t('selling.panel.emptyTitle') : t('selling.noResultsTitle')}
          description={all.length === 0 ? t('selling.panel.emptyBody') : t('selling.noResultsBody')}
        />
      ) : (
        <div ref={scrollRef} className="min-h-0 flex-1 overflow-y-auto">
          <div style={{ height: `${rowVirtualizer.getTotalSize()}px`, position: 'relative' }}>
            {rowVirtualizer.getVirtualItems().map((virtualRow) => {
              const item = items[virtualRow.index];
              const quote = market.data?.[item.id];
              const reason = sellReason(item, quote?.owned);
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
                      {(quote?.marketUrl ?? item.marketUrl) && (
                        <button
                          type="button"
                          onClick={() => openMarket(quote?.marketUrl ?? item.marketUrl!)}
                          title={t('selling.row.openMarket')}
                          aria-label={t('selling.row.openMarket')}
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
                          {t('selling.row.currencyMismatch')}
                        </span>
                      )}
                      {item.enabled && (
                        <span
                          className={`inline-flex items-center gap-1 rounded px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide ${reason === 'active' ? 'bg-primary-soft text-primary' : 'bg-warning-soft text-warning'}`}
                          title={t(`selling.row.${reason}Hint`)}
                        >
                          <span
                            className={`h-1.5 w-1.5 rounded-full ${reason === 'active' ? 'bg-primary' : 'bg-warning'}`}
                          />
                          {t(`selling.row.${reason}`)}
                        </span>
                      )}
                      <QuantityStepper
                        name={item.name}
                        value={item.quantity}
                        title={t('selling.row.remainingHint')}
                        onCommit={(quantity) => patch.mutate({ id: item.id, change: () => ({ quantity }) })}
                      />
                      {quote != null && (
                        <span
                          className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums"
                          title={t('selling.row.ownedHint')}
                        >
                          {t('selling.row.owned', { count: quote.owned })}
                        </span>
                      )}
                      {(quote?.locked ?? 0) > 0 && (
                        <span
                          className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums"
                          title={t('selling.row.waitingForLockHint')}
                        >
                          {quote!.locked === quote!.owned
                            ? t('selling.row.waitingForLock', { count: quote!.locked })
                            : t('selling.row.waitingForLockPartial', { locked: quote!.locked, owned: quote!.owned })}
                        </span>
                      )}
                      {quote?.position != null && (
                        <span
                          className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums"
                          title={t('selling.row.positionHint')}
                        >
                          {quote.positionEnd != null && quote.positionEnd > quote.position
                            ? t('selling.row.positionRange', { low: quote.position, high: quote.positionEnd })
                            : t('selling.row.position', { position: quote.position })}
                        </span>
                      )}
                    </div>
                    {item.name !== item.marketHashName && (
                      <p className="mt-0.5 truncate font-mono text-xs text-muted">{item.marketHashName}</p>
                    )}
                  </div>
                  <div className="hidden shrink-0 whitespace-nowrap text-right text-xs text-muted sm:block">
                    <p>{t('selling.row.base', { price: formatMoney(item.basePrice, item.currency) })}</p>
                    <p>{t('selling.row.min', { price: formatMoney(item.minPrice, item.currency) })}</p>
                    {quote?.myAsk != null && (
                      <p className="font-medium text-accent">
                        {t('selling.row.myAsk', { price: formatMoney(quote.myAsk, item.currency) })}
                      </p>
                    )}
                    {quote?.lowestAsk != null && (
                      <p className="text-primary">
                        {t('selling.row.lowestAsk', { price: formatMoney(quote.lowestAsk, item.currency) })}
                      </p>
                    )}
                  </div>
                  <Switch
                    checked={item.enabled}
                    onChange={() => patch.mutate({ id: item.id, change: (s) => ({ enabled: !s.enabled }) })}
                    title={t('selling.row.toggle')}
                    ariaLabel={t('selling.row.toggle')}
                    label={
                      <span className="hidden sm:inline">
                        {item.enabled ? t('selling.row.enabled') : t('selling.row.paused')}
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

      <SellItemDialog
        open={dialogOpen}
        initial={editing}
        quote={editing ? (market.data?.[editing.id] ?? null) : null}
        pending={update.isPending}
        error={error?.message}
        onClose={() => setDialogOpen(false)}
        onEdit={(input: UpdateSellItemRequest) => editing && update.mutate({ id: editing.id, data: input })}
      />

      <AddSellItemsDialog open={adding} onClose={() => setAdding(false)} />

      <ConfirmDialog
        open={confirmClear}
        title={t('selling.panel.clearConfirmTitle')}
        body={t('selling.panel.clearConfirmBody')}
        confirmLabel={t('selling.panel.clearConfirm')}
        pending={clear.isPending}
        onConfirm={() => clear.mutate()}
        onClose={() => setConfirmClear(false)}
      />
    </Panel>
  );
}
