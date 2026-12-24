import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { OperatorResponse } from '../api/generated/model';
import { useGetOperators } from '../api/generated/operators/operators';
import { Page } from '../components/Page';
import { SteamOperatorCard } from '../components/operators/SteamOperatorCard';
import { TmOperatorCard } from '../components/operators/TmOperatorCard';
import { LoadError } from '../components/ui/LoadError';
import { Spinner } from '../components/ui/Spinner';
import { byDisplayOrder } from '../operators';
import { PUSH_FALLBACK_MS } from '../realtime';

export function Operators() {
  const { t } = useTranslation();
  const operators = useGetOperators({ query: { refetchInterval: PUSH_FALLBACK_MS } });

  return (
    <Page title={t('operators.title')} description={t('operators.subtitle')}>
      <div className="mx-auto max-w-2xl space-y-4">
        {operators.isPending && (
          <div className="flex justify-center py-6">
            <Spinner className="h-5 w-5" />
          </div>
        )}

        {operators.isError && !operators.data && (
          <LoadError error={operators.error} onRetry={() => operators.refetch()} />
        )}

        {operators.data && <OperatorList operators={operators.data} />}
      </div>
    </Page>
  );
}

// Mounted once the first answer is in, so the lazy initial state below is decided from real data exactly once: a later
// poll that says a card is now ready must not snap it shut under someone typing in it.
function OperatorList({ operators }: { operators: OperatorResponse[] }) {
  // Each card opens on its own, so two venues' settings can be compared side by side.
  const [open, setOpen] = useState<ReadonlySet<string>>(() => needingAttention(operators));

  const toggle = (id: string) =>
    setOpen((current) => {
      const next = new Set(current);
      if (!next.delete(id)) {
        next.add(id);
      }
      return next;
    });

  // One component per venue: what a venue configures is exactly what differs between venues, so there is no generic card
  // driven by a shape flag. Steam here is the *market*; the account itself lives in /steam.
  return [...operators].sort(byDisplayOrder).map((operator) => {
    const Card = operator.id === 'tm' ? TmOperatorCard : SteamOperatorCard;
    return (
      <Card key={operator.id} operator={operator} open={open.has(operator.id)} onToggle={() => toggle(operator.id)} />
    );
  });
}

// A broken venue always opens. One that isn't set up opens only while nothing is ready yet - first-time setup - since the
// Steam Market is optional and would otherwise spring open on every visit for someone who never wants it. Paused stays shut.
function needingAttention(operators: OperatorResponse[]): ReadonlySet<string> {
  const nothingReady = !operators.some((o) => o.status === 'ready');
  return new Set(
    operators
      .filter((o) => o.status === 'needs_attention' || (o.status === 'not_set_up' && nothingReady))
      .map((o) => o.id)
  );
}
