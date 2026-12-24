import { useTranslation } from 'react-i18next';
import { useGetBotStatus } from '../api/generated/bot/bot';
import { useGetBuying } from '../api/generated/buying/buying';
import { Page } from '../components/Page';
import { BuyingPanel } from '../components/BuyingPanel';
import { IconEye, IconReceipt, IconWallet } from '../components/icons';
import { StatCard } from '../components/ui/StatCard';
import { VenueTotals } from '../components/VenueTotals';
import { formatMoney } from '../money';
import { operatorName, useOperators } from '../operators';
import { PUSH_FALLBACK_MS } from '../realtime';

export function Buying() {
  const { t } = useTranslation();
  const operators = useOperators();
  const bot = useGetBotStatus({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const buyItems = useGetBuying({ query: { refetchInterval: PUSH_FALLBACK_MS } });

  // One row per venue holding money, never a total: each wallet is in its own currency and converting between them would
  // invent a rate. Ready rather than merely enabled, because that is when a balance means anything.
  const wallets = [...operators.values()].filter((o) => o.status === 'ready');
  const activeWatches = (buyItems.data ?? []).filter((w) => w.active).length;
  const bought = (bot.data?.today ?? []).reduce((sum, row) => sum + row.purchases, 0);

  return (
    <Page title={t('buying.title')} description={t('buying.subtitle')} fill>
      <div className="flex min-h-0 flex-1 flex-col gap-6 overflow-y-auto short:gap-4">
        {/* Without a floor the panel is crushed to nothing by the shrink-0 stat grid once the cards stack. */}
        <div className="flex min-h-[18rem] flex-1 flex-col">
          <BuyingPanel />
        </div>

        {/* Hidden in a short window: the list is what's worked with there, and balances are on Operators too. */}
        <div className="grid shrink-0 grid-cols-1 gap-4 sm:grid-cols-3 short:hidden">
          <StatCard
            icon={<IconWallet className="h-4 w-4" />}
            label={t('dashboard.stat.balance')}
            value={
              wallets.length === 0 ? (
                '—'
              ) : (
                <span className="block space-y-1 text-lg">
                  {wallets.map((wallet) => (
                    <span key={wallet.id} className="flex items-baseline justify-between gap-3">
                      <span className="truncate text-xs font-medium text-muted">{operatorName(wallet.id, t)}</span>
                      <span className="tabular-nums">
                        {wallet.balance != null && wallet.currency ? formatMoney(wallet.balance, wallet.currency) : '—'}
                      </span>
                    </span>
                  ))}
                </span>
              )
            }
            hint={
              wallets.length === 0
                ? t('dashboard.stat.balanceConnect')
                : wallets.some((w) => w.balance == null)
                  ? t('dashboard.stat.balanceAwaiting')
                  : undefined
            }
          />
          <StatCard
            icon={<IconEye className="h-4 w-4" />}
            label={t('dashboard.stat.watches')}
            value={String(activeWatches)}
            hint={activeWatches === 0 ? t('dashboard.stat.watchesHint') : t('dashboard.stat.watchesActive')}
          />
          <StatCard
            icon={<IconReceipt className="h-4 w-4" />}
            label={t('dashboard.stat.purchases')}
            value={
              <VenueTotals rows={bot.data?.today ?? []} count={(row) => row.purchases} amount={(row) => row.spent} />
            }
            hint={!bot.isPending && bought === 0 ? t('dashboard.stat.purchasesEmpty') : undefined}
          />
        </div>
      </div>
    </Page>
  );
}
