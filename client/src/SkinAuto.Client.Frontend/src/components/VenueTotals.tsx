import { useTranslation } from 'react-i18next';
import type { VenueTotalResponse as VenueTotal } from '../api/generated/model';
import { formatMoney } from '../money';
import { operatorName } from '../operators';

// The balance card's row exactly - venue name left, the money right, one line each - with the count as a small marker
// in front of the amount. No grand total on purpose: the venues price in different currencies, and one number across
// them would invent a rate. Venues with nothing today are dropped rather than shown as zero, so the card stays about
// what actually happened.
export function VenueTotals({
  rows,
  count,
  amount
}: {
  rows: VenueTotal[];
  count: (row: VenueTotal) => number;
  amount: (row: VenueTotal) => number;
}) {
  const { t } = useTranslation();
  const active = rows.filter((row) => count(row) > 0);

  if (active.length === 0) {
    return <>—</>;
  }

  return (
    <span className="block space-y-1 text-lg">
      {active.map((row) => (
        <span key={`${row.operator}-${row.currency ?? ''}`} className="flex items-baseline justify-between gap-3">
          <span className="truncate text-xs font-medium text-muted">{operatorName(row.operator, t)}</span>
          <span className="shrink-0 whitespace-nowrap tabular-nums">
            <span className="mr-2 text-xs text-muted">{t('dashboard.stat.venueCount', { count: count(row) })}</span>
            {row.currency != null ? formatMoney(amount(row), row.currency) : '—'}
          </span>
        </span>
      ))}
    </span>
  );
}
