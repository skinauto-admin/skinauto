import { useQueryClient } from '@tanstack/react-query';
import { type ReactNode, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useGetOperators } from '../api/generated/operators/operators';
import {
  getGetSettingsQueryKey,
  useGetSettings,
  usePostSettingsOnboardingDismiss
} from '../api/generated/settings/settings';
import { useOperators } from '../operators';
import { ConnectSteamBody } from './sending/ConnectSteam';
import { IconCheck } from './icons';
import { Brandmark } from './ui/Brandmark';
import { Button } from './ui/Button';
import { cn } from './ui/utils';

function Step({
  n,
  title,
  desc,
  done,
  optional,
  last,
  children
}: {
  n: number;
  title: string;
  desc: string;
  done: boolean;
  optional?: string;
  last?: boolean;
  children: ReactNode;
}) {
  return (
    <div className="relative flex gap-3.5">
      {!last && <span className="absolute bottom-1 left-3 top-8 w-px bg-border" aria-hidden="true" />}
      <span
        className={cn(
          'z-10 flex h-6 w-6 shrink-0 items-center justify-center rounded-full text-xs font-semibold',
          done ? 'bg-primary text-white' : 'border border-border-strong bg-surface text-muted'
        )}
      >
        {done ? <IconCheck className="h-3.5 w-3.5" /> : n}
      </span>
      <div className="min-w-0 flex-1 space-y-2 pb-1">
        <div>
          <h3 className="flex items-center gap-2 text-sm font-semibold text-ink">
            {title}
            {optional != null && (
              <span className="rounded-full border border-border bg-surface-muted px-2 py-0.5 text-[11px] font-medium text-muted">
                {optional}
              </span>
            )}
          </h3>
          <p className="text-xs text-muted">{desc}</p>
        </div>
        {children}
      </div>
    </div>
  );
}

export function OnboardingWizard() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const settings = useGetSettings();
  const operators = useOperators();
  // Same cache entry as useOperators; read here only to know whether the venues have answered yet.
  const operatorsLoaded = useGetOperators().isSuccess;
  // Saved by the app, not in the webview: a shipped build serves the UI on a new port each launch, and the webview's
  // storage is keyed by origin, so a flag kept there was forgotten on every start.
  const persistDismissal = usePostSettingsOnboardingDismiss({
    mutation: { onSuccess: () => queryClient.invalidateQueries({ queryKey: getGetSettingsQueryKey() }) }
  });
  const [dismissedNow, setDismissedNow] = useState(false);

  const connected = settings.data?.steamConnected ?? false;
  // Configured is enough: a venue needing attention says so on its own card, and is not a reason to re-run setup.
  const hasVenue = [...operators.values()].some((o) => o.status !== 'not_set_up');

  // Waiting for the venues too: they answer last, and deciding before they do flashed the wizard at people already set up.
  if (
    dismissedNow ||
    !settings.data ||
    settings.data.onboardingDismissed ||
    !operatorsLoaded ||
    (connected && hasVenue)
  ) {
    return null;
  }

  const dismiss = () => {
    setDismissedNow(true);
    persistDismissal.mutate();
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4">
      <div className="flex max-h-[90vh] w-full max-w-md flex-col overflow-hidden rounded-card border border-border bg-surface shadow-[0_24px_70px_-20px_rgba(23,35,27,0.45)]">
        <div className="flex items-center gap-3 border-b border-border px-6 py-5">
          <Brandmark className="h-9 w-9 shrink-0" />
          <div className="min-w-0">
            <h2 className="text-base font-semibold tracking-tight text-ink">{t('onboarding.title')}</h2>
            <p className="mt-0.5 text-xs leading-relaxed text-muted">{t('onboarding.subtitle')}</p>
          </div>
        </div>

        <div className="space-y-6 overflow-y-auto px-6 py-6">
          <Step n={1} title={t('onboarding.steamTitle')} desc={t('onboarding.steamDesc')} done={connected}>
            {connected ? (
              <p className="text-sm font-medium text-primary">{t('onboarding.steamDone')}</p>
            ) : (
              <ConnectSteamBody />
            )}
          </Step>

          <Step
            n={2}
            title={t('onboarding.venueTitle')}
            desc={t('onboarding.venueDesc')}
            done={hasVenue}
            optional={t('onboarding.venueOptional')}
            last
          >
            {hasVenue ? (
              <p className="text-sm font-medium text-primary">{t('onboarding.venueDone')}</p>
            ) : (
              <a href="#/operators" onClick={dismiss}>
                <Button size="sm">{t('onboarding.venueAction')}</Button>
              </a>
            )}
          </Step>
        </div>

        <div className="flex items-center justify-between gap-3 border-t border-border px-6 py-4">
          <Button size="sm" variant="ghost" onClick={dismiss}>
            {t('onboarding.skip')}
          </Button>
          {/* Steam alone is a working install: the engine starts on it and simply has nothing to trade yet. */}
          {connected && (
            <Button size="sm" onClick={dismiss}>
              {t('onboarding.finish')}
            </Button>
          )}
        </div>
      </div>
    </div>
  );
}
