import { useTranslation } from 'react-i18next';
import { useGetBotStatus } from '../api/generated/bot/bot';
import type { GetSellingMarket200, SellItemResponse } from '../api/generated/model';
import { useGetSelling, useGetSellingMarket } from '../api/generated/selling/selling';
import { Page } from '../components/Page';
import { SellingPanel } from '../components/SellingPanel';
import { IconReceipt, IconTag } from '../components/icons';
import { StatCard } from '../components/ui/StatCard';
import { VenueTotals } from '../components/VenueTotals';
import { PUSH_FALLBACK_MS } from '../realtime';

function isActive(item: SellItemResponse, market: GetSellingMarket200 | undefined): boolean {
  if (!item.enabled || item.quantity === 0) return false;
  return (market?.[item.id]?.owned ?? 0) > 0;
}

export function Selling() {
  const { t } = useTranslation();
  const selling = useGetSelling({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const market = useGetSellingMarket({ query: { refetchInterval: 30000 } });
  const bot = useGetBotStatus({ query: { refetchInterval: PUSH_FALLBACK_MS } });

  const items = selling.data ?? [];
  const listings = items.length;
  const active = items.filter((s) => isActive(s, market.data)).length;
  const sold = (bot.data?.today ?? []).reduce((sum, row) => sum + row.sales, 0);

  return (
    <Page title={t('selling.title')} description={t('selling.subtitle')} fill>
      <div className="flex min-h-0 flex-1 flex-col gap-6 overflow-y-auto short:gap-4">
        {/* Without a floor the panel is crushed to nothing by the shrink-0 stat grid once the cards stack. */}
        <div className="flex min-h-[18rem] flex-1 flex-col">
          <SellingPanel />
        </div>

        {/* Hidden in a short window: the list is what's worked with there, and balances are on Operators too. */}
        <div className="grid shrink-0 grid-cols-1 gap-4 sm:grid-cols-3 short:hidden">
          <StatCard
            icon={<IconTag className="h-4 w-4" />}
            label={t('selling.stat.listings')}
            value={String(listings)}
            hint={listings === 0 ? t('selling.stat.listingsHint') : t('selling.stat.listingsActive')}
          />
          <StatCard
            icon={<IconTag className="h-4 w-4" />}
            label={t('selling.stat.active')}
            value={String(active)}
            hint={active === 0 ? t('selling.stat.activeHint') : t('selling.stat.activeSelling')}
          />
          <StatCard
            icon={<IconReceipt className="h-4 w-4" />}
            label={t('selling.stat.sold')}
            value={<VenueTotals rows={bot.data?.today ?? []} count={(row) => row.sales} amount={(row) => row.earned} />}
            hint={!bot.isPending && sold === 0 ? t('selling.stat.soldEmpty') : undefined}
          />
        </div>
      </div>
    </Page>
  );
}
