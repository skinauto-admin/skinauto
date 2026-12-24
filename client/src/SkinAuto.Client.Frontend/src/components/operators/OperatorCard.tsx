import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { OperatorResponseActivity, OperatorResponseStatus } from '../../api/generated/model';
import { IconChevronDown } from '../icons';
import { Card } from '../ui/Card';
import { StatusPill } from '../ui/StatusPill';
import { cn } from '../ui/utils';

const tones = {
  not_set_up: 'neutral',
  needs_attention: 'danger',
  paused: 'warning',
  ready: 'positive',
  checking: 'neutral'
} as const;

export function OperatorStatusPill({ status }: { status: OperatorResponseStatus }) {
  const { t } = useTranslation();
  return <StatusPill tone={tones[status]}>{t(`operators.status.${status}`)}</StatusPill>;
}

const activityDot = {
  idle: 'bg-border-strong',
  starting: 'bg-border-strong',
  working: 'bg-positive',
  failing: 'bg-danger'
} as const;

// What the bot is doing with this venue, on the head so reading it never costs an expand. Two words at most: this sits
// beside the name, the summary and the status pill on a head that has to survive 420px, and the title carries the
// sentence for anyone who wants it.
//
// Silent only for a venue that is not ready - there the status pill is the thing to read, and "starting up" about a
// market that will never start would be a lie. "Not running" is said out loud rather than left blank: a card showing
// nothing is exactly what made it impossible to tell a stopped bot from a broken one.
export function VenueActivityBadge({
  operator
}: {
  operator: { status: OperatorResponseStatus; activity: OperatorResponseActivity };
}) {
  const { t } = useTranslation();

  if (operator.status !== 'ready') {
    return null;
  }

  const { activity } = operator;
  return (
    <span
      title={t(`operators.activity.${activity}Hint`)}
      className={cn(
        'flex shrink-0 items-center gap-1.5 whitespace-nowrap text-xs',
        activity === 'failing' ? 'text-danger' : 'text-muted'
      )}
    >
      <span className={cn('h-1.5 w-1.5 rounded-full', activityDot[activity])} />
      {t(`operators.activity.${activity}`)}
    </span>
  );
}

interface OperatorCardProps {
  name: string;
  icon: ReactNode;
  pill: ReactNode;
  summary?: ReactNode;
  // Live state, shown on the head so reading it never costs an expand.
  aside?: ReactNode;
  open: boolean;
  onToggle: () => void;
  children: ReactNode;
}

// The head has to survive the 420px viewport: name and summary truncate, everything beside them is shrink-0.
export function OperatorCard({ name, icon, pill, summary, aside, open, onToggle, children }: OperatorCardProps) {
  const { t } = useTranslation();

  return (
    <Card className="overflow-hidden">
      <button
        type="button"
        onClick={onToggle}
        aria-expanded={open}
        aria-label={t(open ? 'operators.collapse' : 'operators.expand', { name })}
        className="flex w-full items-center gap-3 px-4 py-3.5 text-left transition-colors hover:bg-surface-muted/60"
      >
        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-control bg-primary-soft text-primary">
          {icon}
        </span>
        <span className="min-w-0 flex-1">
          <span className="flex items-center gap-2">
            <span className="truncate text-sm font-semibold text-ink">{name}</span>
          </span>
          {summary != null && <span className="mt-0.5 block truncate text-xs text-muted">{summary}</span>}
        </span>
        {aside}
        {pill}
        <IconChevronDown className={cn('h-4 w-4 shrink-0 text-muted transition-transform', open && 'rotate-180')} />
      </button>
      {open && <div className="space-y-5 border-t border-border px-4 py-4">{children}</div>}
    </Card>
  );
}

// What the configured interval works out to once every watched item has had its turn. Silent while the two agree: the
// number only needs saying when it is not the one the user typed.
export function EffectiveInterval({
  operator
}: {
  operator: { effectiveIntervalSeconds: number; pollIntervalSeconds: number; watchedItems: number };
}) {
  const { t } = useTranslation();

  return operator.effectiveIntervalSeconds > operator.pollIntervalSeconds ? (
    <p className="text-xs text-warning">
      {t('operators.pollIntervalStretched', {
        count: operator.watchedItems,
        seconds: operator.effectiveIntervalSeconds
      })}
    </p>
  ) : null;
}

// The currency is read from the balance, so only a venue whose balance is being asked for will ever detect one. A venue
// with no key, a rejected key or switched off would show "Detecting…" forever.
export function VenueCurrency({ operator }: { operator: { currency: string | null; status: OperatorResponseStatus } }) {
  const { t } = useTranslation();

  if (operator.currency) {
    return operator.currency.toUpperCase();
  }

  if (operator.status === 'ready' || operator.status === 'checking') {
    return t('operators.currencyDetecting');
  }

  return operator.status === 'not_set_up' ? t('operators.currencyAfterSetup') : '—';
}

export function OperatorSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="space-y-3">
      <h3 className="text-xs font-semibold uppercase tracking-wide text-muted">{title}</h3>
      {children}
    </section>
  );
}
