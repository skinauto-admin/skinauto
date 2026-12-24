import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useGetBotPurchases } from '../api/generated/bot/bot';
import type { PurchaseLogResponse, SettingsResponse, UpdateSettingsRequest } from '../api/generated/model';
import { getGetSettingsQueryKey, useGetSettings, usePutSettings } from '../api/generated/settings/settings';
import { formatMoney } from '../money';
import { currencyOf, useOperators } from '../operators';
import { OperatorChip } from './operators/OperatorChip';
import { IconActivity, IconChevronUp, IconReceipt } from './icons';
import { EmptyState } from './ui/EmptyState';
import { LoadError } from './ui/LoadError';
import { Spinner } from './ui/Spinner';
import { ItemThumb } from './ui/ItemThumb';
import { StatusPill } from './ui/StatusPill';
import { cn } from './ui/utils';
import { PUSH_FALLBACK_MS } from '../realtime';

// PUT /api/settings replaces the whole object: a field omitted here is not left alone, it reverts to the
// request DTO's default on the host (KeepRunningOnClose defaults to true), silently undoing the user's choice.
const toSaveBody = (settings: SettingsResponse | undefined, activityCollapsed: boolean): UpdateSettingsRequest => ({
  language: settings?.language ?? 'en',
  verboseActivity: settings?.verboseActivity ?? false,
  notificationsEnabled: settings?.notificationsEnabled ?? true,
  keepRunningOnClose: settings?.keepRunningOnClose ?? true,
  activityCollapsed
});

const SYSTEM_STATUSES = new Set([
  'buying_started',
  'buying_stopped',
  'selling_started',
  'selling_stopped',
  'orders_cleared',
  'sales_cleared',
  'went_online',
  'online_failed',
  'update_available'
]);

const tone = (status: string): 'positive' | 'danger' | 'warning' | 'neutral' => {
  switch (status) {
    case 'purchased':
    case 'sold':
      return 'positive';
    case 'failed':
    case 'venue_failing':
      return 'danger';
    case 'venue_recovered':
      return 'positive';
    case 'dry_run':
    case 'unconfirmed':
      return 'warning';
    default:
      return 'neutral';
  }
};

const relativeTime = (iso: string) => {
  const diffMs = Date.now() - new Date(iso).getTime();
  const diffMin = Math.round(diffMs / 60000);
  if (diffMin < 1) return 'just now';
  if (diffMin < 60) return `${diffMin}m ago`;
  const diffHr = Math.round(diffMin / 60);
  if (diffHr < 24) return `${diffHr}h ago`;
  return new Date(iso).toLocaleDateString();
};

export function ActivityLog() {
  const { t } = useTranslation();
  const operators = useOperators();
  const purchases = useGetBotPurchases({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const entries = purchases.data ?? [];

  const queryClient = useQueryClient();
  const settings = useGetSettings();

  const [collapsed, setCollapsed] = useState(true);
  const [synced, setSynced] = useState(false);
  if (!synced && settings.data) {
    setSynced(true);
    setCollapsed(settings.data.activityCollapsed);
  }

  const persist = usePutSettings({
    mutation: { onSuccess: () => queryClient.invalidateQueries({ queryKey: getGetSettingsQueryKey() }) }
  });

  const toggle = () => {
    const next = !collapsed;
    setCollapsed(next);
    if (settings.data) {
      persist.mutate({ data: toSaveBody(settings.data, next) });
    }
  };

  const statusLabel = (entry: PurchaseLogResponse) => {
    const key = `purchase.status.${entry.status}`;
    const label = t(key);
    return label === key ? entry.status : label;
  };

  const systemLabel = (entry: PurchaseLogResponse) => {
    if (entry.status === 'orders_cleared') return t('activity.ordersCleared', { count: entry.count ?? 0 });
    if (entry.status === 'sales_cleared') return t('activity.salesCleared', { count: entry.count ?? 0 });
    if (entry.status === 'update_available') return t('activity.updateAvailable', { version: entry.marketHashName });
    return statusLabel(entry);
  };

  const newest = entries[0];

  return (
    <section className="shrink-0 border-t border-border bg-surface">
      <button
        type="button"
        onClick={toggle}
        aria-expanded={!collapsed}
        className="flex w-full items-center gap-3 px-5 py-3 text-left transition-colors hover:bg-surface-muted lg:px-8"
      >
        <span className="text-primary">
          <IconActivity className="h-4 w-4" />
        </span>
        <h2 className="text-sm font-semibold text-ink">{t('activity.title')}</h2>
        <span className="inline-flex h-5 min-w-5 items-center justify-center rounded-full bg-surface-muted px-1.5 text-xs font-medium tabular-nums text-muted">
          {entries.length}
        </span>
        <span className="ml-auto flex items-center gap-3 text-xs text-muted">
          {newest && (
            <span className="hidden sm:inline">{t('activity.updated', { time: relativeTime(newest.timestamp) })}</span>
          )}
          <IconChevronUp className={cn('h-4 w-4 transition-transform', collapsed && 'rotate-180')} />
        </span>
      </button>

      {!collapsed && (
        <div className="max-h-56 overflow-y-auto border-t short:max-h-24 border-border">
          {purchases.isPending ? (
            <div className="flex justify-center py-6">
              <Spinner className="h-5 w-5" />
            </div>
          ) : purchases.isError && !purchases.data ? (
            <LoadError error={purchases.error} onRetry={() => purchases.refetch()} />
          ) : entries.length === 0 ? (
            <EmptyState
              icon={<IconReceipt className="h-5 w-5" />}
              title={t('activity.emptyTitle')}
              description={t('activity.emptyBody')}
            />
          ) : (
            <ul className="divide-y divide-border">
              {entries.map((entry) => {
                const system = SYSTEM_STATUSES.has(entry.status);
                return (
                  <li key={entry.id} className="flex items-center gap-3 px-5 py-2.5 lg:px-8">
                    {system ? (
                      <>
                        <span className="flex h-8 w-8 shrink-0 items-center justify-center rounded bg-surface-muted text-muted">
                          <IconActivity className="h-4 w-4" />
                        </span>
                        {/* Presence rows belong to one venue; the profile-wide ones (buying started, update available)
                            carry no operator and stay as they were. */}
                        {entry.operator != null && <OperatorChip operator={entry.operator} group={entry.group} />}
                      </>
                    ) : (
                      <>
                        <ItemThumb src={entry.imageUrl} hashName={entry.marketHashName} size={32} />
                        <OperatorChip operator={entry.operator} group={entry.group} />
                      </>
                    )}
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-sm font-medium text-ink">
                        {system ? systemLabel(entry) : entry.marketHashName}
                      </p>
                      <p className="text-xs text-muted">
                        {new Date(entry.timestamp).toLocaleString()}
                        {entry.stage && <span className="text-muted"> · {entry.stage}</span>}
                      </p>
                    </div>
                    {!system && (
                      <span className="text-sm tabular-nums text-ink">
                        {/* The row's own currency, stamped when it was written. Older rows have none, so the live venue
                            currency stands in rather than showing a bare number for existing history. */}
                        {formatMoney(entry.price, entry.currency ?? currencyOf(operators, entry.operator))}
                      </span>
                    )}
                    {!system && <StatusPill tone={tone(entry.status)}>{statusLabel(entry)}</StatusPill>}
                  </li>
                );
              })}
            </ul>
          )}
        </div>
      )}
    </section>
  );
}
