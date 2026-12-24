import { useQueryClient } from '@tanstack/react-query';
import { type ReactNode, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import {
  getGetBotStatusQueryKey,
  useGetBotStatus,
  usePostBotBuyingStart,
  usePostBotBuyingStop,
  usePostBotSellingStart,
  usePostBotSellingStop
} from '../api/generated/bot/bot';
import { useGetSettings } from '../api/generated/settings/settings';
import { useOperators } from '../operators';
import { IconChevronRight, IconEye, IconKey, IconPower, IconTag } from './icons';
import { Button } from './ui/Button';
import { cn } from './ui/utils';
import { PUSH_FALLBACK_MS } from '../realtime';

type HealthTone = 'positive' | 'warning' | 'neutral';

// The sidebar collapses to a 64px icon rail below Tailwind's `lg` (1024px); mirror that breakpoint in JS so the bot
// controls switch to a compact icon-only rail instead of disappearing.
const COMPACT_QUERY = '(max-width: 1023px)';

function useIsCompact() {
  return useSyncExternalStore(
    (onChange) => {
      const mql = window.matchMedia(COMPACT_QUERY);
      mql.addEventListener('change', onChange);
      return () => mql.removeEventListener('change', onChange);
    },
    () => window.matchMedia(COMPACT_QUERY).matches,
    () => false
  );
}

function RailControl({
  icon,
  label,
  active,
  pending,
  disabled,
  disabledReason,
  onToggle
}: {
  icon: ReactNode;
  label: string;
  active: boolean;
  pending: boolean;
  disabled?: boolean;
  disabledReason?: string;
  onToggle: () => void;
}) {
  const { t } = useTranslation();
  const title = disabled
    ? (disabledReason ?? t(active ? 'dashboard.stopSection' : 'dashboard.startSection', { section: label }))
    : t(active ? 'dashboard.stopSection' : 'dashboard.startSection', { section: label });
  return (
    <button
      type="button"
      onClick={onToggle}
      disabled={pending || disabled}
      title={title}
      aria-label={title}
      className={cn(
        'grid h-9 w-9 place-items-center rounded-control border transition-colors disabled:opacity-50',
        active
          ? 'border-primary/30 bg-primary text-white shadow-soft'
          : 'border-border bg-surface-muted/60 text-muted hover:text-ink'
      )}
    >
      {icon}
    </button>
  );
}

function EngineControl({
  icon,
  label,
  active,
  pending,
  disabled,
  disabledReason,
  onToggle
}: {
  icon: ReactNode;
  label: string;
  active: boolean;
  pending: boolean;
  disabled?: boolean;
  disabledReason?: string;
  onToggle: () => void;
}) {
  const { t } = useTranslation();
  return (
    <div
      className={cn(
        'flex items-center gap-2.5 rounded-control border px-2.5 py-1.5 transition-colors',
        active ? 'border-primary/30 bg-primary-soft/60' : 'border-border bg-surface-muted/50',
        pending && 'opacity-60'
      )}
    >
      <span className={cn('shrink-0 transition-colors', active ? 'text-primary' : 'text-muted')}>{icon}</span>
      <span className="flex-1 truncate text-sm font-medium text-ink">{label}</span>
      {active && (
        <span className="relative flex h-1.5 w-1.5">
          <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-primary opacity-60" />
          <span className="relative inline-flex h-1.5 w-1.5 rounded-full bg-primary" />
        </span>
      )}
      <Button
        size="xs"
        variant={active ? 'dangerOutline' : 'primary'}
        disabled={pending || disabled}
        onClick={onToggle}
        title={disabled ? disabledReason : undefined}
        aria-label={
          disabled && disabledReason
            ? disabledReason
            : t(active ? 'dashboard.stopSection' : 'dashboard.startSection', { section: label })
        }
        className="min-w-[3.5rem]"
      >
        {t(active ? 'dashboard.stop' : 'dashboard.start')}
      </Button>
    </div>
  );
}

function HealthLine({ icon, text, tone }: { icon: ReactNode; text: string; tone: HealthTone }) {
  const dot = tone === 'positive' ? 'bg-primary' : tone === 'warning' ? 'bg-warning' : 'bg-muted';
  return (
    <div className="flex items-center gap-2 px-2.5 py-1.5">
      <span className="shrink-0 text-muted">{icon}</span>
      <span className="flex-1 truncate text-xs text-ink-soft">{text}</span>
      <span className={cn('h-1.5 w-1.5 shrink-0 rounded-full', dot)} />
    </div>
  );
}

function HealthAction({ icon, text, href }: { icon: ReactNode; text: string; href: string }) {
  return (
    <a href={href} className="flex items-center gap-2 px-2.5 py-1.5 text-warning transition-colors hover:bg-warning/10">
      <span className="shrink-0">{icon}</span>
      <span className="flex-1 truncate text-xs font-medium">{text}</span>
      <IconChevronRight className="h-3.5 w-3.5 shrink-0 opacity-70" />
    </a>
  );
}

export function BotControl() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const bot = useGetBotStatus({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const settings = useGetSettings();
  const operators = useOperators();

  const invalidateBot = () => queryClient.invalidateQueries({ queryKey: getGetBotStatusQueryKey() });
  const startBuying = usePostBotBuyingStart({ mutation: { onSuccess: invalidateBot } });
  const stopBuying = usePostBotBuyingStop({ mutation: { onSuccess: invalidateBot } });
  const startSelling = usePostBotSellingStart({ mutation: { onSuccess: invalidateBot } });
  const stopSelling = usePostBotSellingStop({ mutation: { onSuccess: invalidateBot } });

  const buying = bot.data?.buying ?? false;
  const selling = bot.data?.selling ?? false;
  const steamConnected = settings.data?.steamConnected ?? false;
  // Steam alone gates the start: a trading venue can be unconfigured or unreachable and the engine still has work to do
  // on the others, so its state reaches the user through its own card instead of a locked button.
  const ready = steamConnected;
  const venues = [...operators.values()];
  const readyVenues = venues.filter((o) => o.status === 'ready').length;
  const buyingBusy = startBuying.isPending || stopBuying.isPending;
  const sellingBusy = startSelling.isPending || stopSelling.isPending;
  const actionError = [startBuying, stopBuying, startSelling, stopSelling].find((m) => m.isError)?.error ?? null;
  const compact = useIsCompact();

  const toggleBuying = () => (buying ? stopBuying.mutate() : startBuying.mutate());
  const toggleSelling = () => (selling ? stopSelling.mutate() : startSelling.mutate());

  const errorNode = actionError ? (
    <p className="text-xs text-danger" role="alert">
      {actionError instanceof Error ? actionError.message : t('dashboard.actionFailed')}
    </p>
  ) : null;

  if (compact) {
    return (
      <div className="flex flex-col items-center gap-1.5">
        <RailControl
          icon={<IconEye className="h-[18px] w-[18px]" />}
          label={t('dashboard.buyingToggle')}
          active={buying}
          pending={buyingBusy}
          disabled={!buying && !ready}
          onToggle={toggleBuying}
        />
        <RailControl
          icon={<IconTag className="h-[18px] w-[18px]" />}
          label={t('dashboard.sellingToggle')}
          active={selling}
          pending={sellingBusy}
          disabled={!selling && !ready}
          onToggle={toggleSelling}
        />
        {errorNode && <div className="max-w-16 text-center leading-tight">{errorNode}</div>}
      </div>
    );
  }

  return (
    <div className="space-y-2.5">
      <p className="px-0.5 text-[10px] font-semibold uppercase tracking-[0.14em] text-muted">
        {t('dashboard.botControls')}
      </p>

      <div className="space-y-2">
        <EngineControl
          icon={<IconEye className="h-[18px] w-[18px]" />}
          label={t('dashboard.buyingToggle')}
          active={buying}
          pending={buyingBusy}
          disabled={!buying && !ready}
          onToggle={toggleBuying}
        />
        <EngineControl
          icon={<IconTag className="h-[18px] w-[18px]" />}
          label={t('dashboard.sellingToggle')}
          active={selling}
          pending={sellingBusy}
          disabled={!selling && !ready}
          onToggle={toggleSelling}
        />
      </div>

      <div className="divide-y divide-border overflow-hidden rounded-control border border-border bg-surface-muted/50">
        {steamConnected ? (
          <HealthLine icon={<IconPower className="h-3.5 w-3.5" />} text={t('status.steamConnected')} tone="positive" />
        ) : (
          <HealthAction icon={<IconPower className="h-3.5 w-3.5" />} text={t('status.steamMissing')} href="#/steam" />
        )}
        {readyVenues > 0 && (
          <HealthLine
            icon={<IconKey className="h-3.5 w-3.5" />}
            text={t('status.operatorsReady', { count: readyVenues })}
            tone="positive"
          />
        )}
      </div>

      {errorNode}
    </div>
  );
}
