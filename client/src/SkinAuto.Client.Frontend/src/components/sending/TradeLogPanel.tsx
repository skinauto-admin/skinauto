import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { PendingConfirmationResponse, TradeLogResponse } from '../../api/generated/model';
import {
  getGetSteamConfirmationsPendingQueryKey,
  getGetTradeLogQueryKey,
  useGetSteamConfirmationsPending,
  useGetTradeLog,
  usePostSteamConfirmationsIdAction
} from '../../api/generated/sending/sending';
import { IconReceipt } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import { EmptyState } from '../ui/EmptyState';
import { LoadError } from '../ui/LoadError';
import { Spinner } from '../ui/Spinner';
import { StatusPill } from '../ui/StatusPill';
import { PUSH_FALLBACK_MS } from '../../realtime';

type PendingResolve = { id: string; action: 'allow' | 'deny' };

const HELD = 'unmatched_held';

const statusTone = (status: string) => {
  if (status === 'confirmed') return 'positive' as const;
  if (status === 'failed' || status === 'cancelled') return 'danger' as const;
  if (status === HELD) return 'warning' as const;
  return 'neutral' as const;
};

const relativeTime = (iso: string) => {
  const diffMin = Math.round((Date.now() - new Date(iso).getTime()) / 60000);
  if (diffMin < 1) return 'just now';
  if (diffMin < 60) return `${diffMin}m ago`;
  const diffHr = Math.round(diffMin / 60);
  if (diffHr < 24) return `${diffHr}h ago`;
  return new Date(iso).toLocaleDateString();
};

// Steam's icon is the only thing that visually identifies a confirmation, and it is a remote CDN URL, so a
// neutral tile stands in whenever it is missing or fails to load.
function ConfirmationIcon({ src, compact = false }: { src: string | null; compact?: boolean }) {
  const [failed, setFailed] = useState(false);
  const box = compact ? 'h-7 w-7' : 'h-9 w-9';

  if (!src || failed) {
    return (
      <span
        aria-hidden="true"
        className={`${box} flex shrink-0 items-center justify-center rounded-control border border-border bg-surface-muted text-muted`}
      >
        <IconReceipt className={compact ? 'h-3.5 w-3.5' : 'h-4 w-4'} />
      </span>
    );
  }

  return (
    <img
      src={src}
      alt=""
      onError={() => setFailed(true)}
      className={`${box} shrink-0 rounded-control border border-border bg-surface-muted object-contain p-1`}
    />
  );
}

export function TradeLogPanel() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const log = useGetTradeLog({ query: { refetchInterval: PUSH_FALLBACK_MS } });

  const [pending, setPending] = useState<PendingResolve | null>(null);

  const resolve = usePostSteamConfirmationsIdAction({
    mutation: {
      onSuccess: () => {
        queryClient.invalidateQueries({ queryKey: getGetTradeLogQueryKey() });
        queryClient.invalidateQueries({ queryKey: getGetSteamConfirmationsPendingQueryKey() });
      },
      onSettled: () => setPending(null)
    }
  });

  const resolveError = resolve.isError
    ? resolve.error instanceof Error
      ? resolve.error.message
      : t('sending.log.resolveFailed')
    : null;

  const entries = log.data ?? [];
  const held = entries.filter((e) => e.status === HELD);

  const confirmations = useGetSteamConfirmationsPending({
    query: { refetchInterval: 15000, enabled: held.length > 0 }
  });
  const details = new Map<string, PendingConfirmationResponse>(
    (confirmations.data ?? []).map((c: PendingConfirmationResponse) => [c.tradeOfferId, c])
  );

  const statusLabel = (status: string) => t(`sending.tradeStatus.${status}`, { defaultValue: status });

  const kindLabel = (entry: TradeLogResponse) => {
    if (!entry.kind) {
      return '—';
    }

    const kind = t(`sending.log.kinds.${entry.kind}`);
    const direction =
      entry.direction === 'in' || entry.direction === 'out' ? t(`sending.log.dir.${entry.direction}`) : null;
    return direction ? t('sending.log.kindDirection', { kind, direction }) : kind;
  };

  const rowTitle = (entry: TradeLogResponse) =>
    [
      `${t('sending.log.reference')} #${entry.tradeOfferId}`,
      entry.partner && `${t('sending.log.partner')}: ${entry.partner}`
    ]
      .filter(Boolean)
      .join(' · ');

  // Live detail is fresher, but the stored copy outlives the confirmation on Steam.
  const describe = (entry: TradeLogResponse) => {
    const live = details.get(entry.tradeOfferId);
    return {
      title: live?.headline ?? entry.headline ?? t('sending.log.unknownSender'),
      detail: live?.summary.join(', ') || entry.summary || null,
      icon: live?.icon ?? entry.icon
    };
  };

  return (
    <div className="space-y-6">
      {held.length > 0 && (
        <Panel title={t('sending.log.reviewTitle')} description={t('sending.log.reviewBody')}>
          {resolveError ? (
            <p className="mb-3 text-xs text-danger" role="alert">
              {resolveError}
            </p>
          ) : null}
          <ul className="space-y-2">
            {held.map((entry) => {
              const { title, detail, icon } = describe(entry);
              return (
                <li
                  key={entry.tradeOfferId}
                  title={rowTitle(entry)}
                  className="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-control border border-warning/40 bg-warning-soft/50 px-3 py-2"
                >
                  <ConfirmationIcon src={icon} />
                  <div className="min-w-0 flex-1 basis-40 text-sm">
                    <p className="truncate font-medium text-ink">{title}</p>
                    {detail ? <p className="truncate text-xs text-muted">{detail}</p> : null}
                    <p className="truncate font-mono text-[11px] text-muted">(#{entry.tradeOfferId})</p>
                  </div>
                  <div className="flex shrink-0 gap-2">
                    <Button
                      size="xs"
                      onClick={() => setPending({ id: entry.tradeOfferId, action: 'allow' })}
                      disabled={resolve.isPending}
                    >
                      {t('sending.log.allow')}
                    </Button>
                    <Button
                      size="xs"
                      variant="dangerOutline"
                      onClick={() => setPending({ id: entry.tradeOfferId, action: 'deny' })}
                      disabled={resolve.isPending}
                    >
                      {t('sending.log.deny')}
                    </Button>
                  </div>
                </li>
              );
            })}
          </ul>
        </Panel>
      )}

      <Panel
        title={t('sending.log.title')}
        description={t('sending.log.description')}
        icon={<IconReceipt className="h-4 w-4" />}
      >
        {log.isPending ? (
          <div className="flex justify-center py-6">
            <Spinner className="h-5 w-5" />
          </div>
        ) : log.isError && !log.data ? (
          <LoadError error={log.error} onRetry={() => log.refetch()} />
        ) : entries.length === 0 ? (
          <EmptyState
            icon={<IconReceipt className="h-5 w-5" />}
            title={t('sending.log.emptyTitle')}
            description={t('sending.log.emptyBody')}
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead>
                <tr className="text-xs text-muted">
                  <th className="py-2 pr-3 font-medium">{t('sending.log.confirmation')}</th>
                  <th className="py-2 pr-3 font-medium">{t('sending.log.kind')}</th>
                  <th className="py-2 pr-3 font-medium">{t('sending.log.status')}</th>
                  <th className="py-2 pr-3 font-medium">{t('sending.log.handled')}</th>
                  <th className="py-2 font-medium">{t('sending.log.updated')}</th>
                </tr>
              </thead>
              <tbody>
                {entries.map((entry: TradeLogResponse) => {
                  const { title, detail, icon } = describe(entry);
                  return (
                    <tr key={entry.tradeOfferId} className="border-t border-border align-middle">
                      <td className="py-2 pr-3" title={rowTitle(entry)}>
                        <div className="flex max-w-[14rem] items-center gap-2">
                          <ConfirmationIcon src={icon} compact />
                          <div className="min-w-0">
                            <div className="truncate text-ink">{title}</div>
                            {detail ? <div className="truncate text-xs text-muted">{detail}</div> : null}
                            <div className="truncate font-mono text-[11px] text-muted">(#{entry.tradeOfferId})</div>
                          </div>
                        </div>
                      </td>
                      <td className="py-2 pr-3 whitespace-nowrap text-ink-soft">{kindLabel(entry)}</td>
                      <td className="py-2 pr-3">
                        <StatusPill tone={statusTone(entry.status)}>{statusLabel(entry.status)}</StatusPill>
                      </td>
                      <td className="py-2 pr-3 whitespace-nowrap text-ink-soft">
                        {entry.resolution ? t(`sending.log.resolution.${entry.resolution}`) : '—'}
                      </td>
                      <td
                        className="py-2 whitespace-nowrap text-xs text-muted"
                        title={new Date(entry.updatedAt).toLocaleString()}
                      >
                        {relativeTime(entry.updatedAt)}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      <ConfirmDialog
        open={pending != null}
        tone={pending?.action === 'allow' ? 'primary' : 'danger'}
        title={pending?.action === 'allow' ? t('sending.log.confirmAllowTitle') : t('sending.log.confirmDenyTitle')}
        body={
          pending?.action === 'allow'
            ? t('sending.log.confirmAllowBody', { id: pending.id })
            : t('sending.log.confirmDenyBody', { id: pending?.id })
        }
        confirmLabel={
          pending?.action === 'allow' ? t('sending.log.confirmAllowAction') : t('sending.log.confirmDenyAction')
        }
        pending={resolve.isPending}
        onConfirm={() => pending && resolve.mutate(pending)}
        onClose={() => setPending(null)}
      />
    </div>
  );
}
