import { useMemo } from 'react';
import type { OperatorResponse, OperatorResponseId } from './api/generated/model';
import { useGetOperators } from './api/generated/operators/operators';
import { PUSH_FALLBACK_MS } from './realtime';

export type OperatorMap = Map<OperatorResponseId, OperatorResponse>;

export function operatorName(operator: OperatorResponseId | null, t: (key: string) => string): string {
  return operator ? t(`operators.${operator}.name`) : '';
}

export function useOperators(): OperatorMap {
  const operators = useGetOperators({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  return useMemo(() => new Map((operators.data ?? []).map((o) => [o.id, o])), [operators.data]);
}

// The order the cards are read in, which is not the order the venues are registered in. A Record rather than an array so
// that adding a venue to OperatorResponseId forces a decision here instead of silently landing wherever DI put it.
const displayOrder: Record<OperatorResponseId, number> = { steam: 0, tm: 1 };

export function byDisplayOrder(a: OperatorResponse, b: OperatorResponse): number {
  return displayOrder[a.id] - displayOrder[b.id];
}

// A venue that has not reported a currency yet gets no symbol at all. Falling back to USD - which this did, account-wide,
// before venues had their own - prints "$3.00" beside a hryvnia amount: a number that is right in a currency that is wrong,
// which is worse than an unlabelled one.
// The step a new rule starts with. market.com prices USD/EUR in thousandths, so a cent step cannot undercut a 0.126 ask and
// skips past it instead; its tick is the finest step it accepts. Steam keeps the cent. Null until the venue has reported.
export function defaultPriceStep(operators: OperatorMap, venue: OperatorResponseId): string | null {
  const operator = operators.get(venue);
  if (!operator) return null;
  return venue === 'tm' ? String(operator.priceTick) : '0.01';
}

export function currencyOf(operators: OperatorMap, venue: OperatorResponseId | null): string {
  return (venue && operators.get(venue)?.currency) || '';
}
