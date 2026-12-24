import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAutosave } from '../autosave';
import { AutosaveError } from '../components/ui/AutosaveError';
import { DryRunToggle } from '../components/DryRunToggle';
import { IconGauge, IconPower, IconTrash } from '../components/icons';
import { Page } from '../components/Page';
import { DeviceBackupPanel } from '../components/backup/DeviceBackupPanel';
import { Button } from '../components/ui/Button';
import { Panel } from '../components/ui/Card';
import { Field, Select } from '../components/ui/Field';
import { LoadError } from '../components/ui/LoadError';
import { Spinner } from '../components/ui/Spinner';
import { getGetBotStatusQueryKey, useGetBotStatus, usePostBotDryRun } from '../api/generated/bot/bot';
import { usePostHelpOpenTarget } from '../api/generated/help/help';
import type { SettingsResponse } from '../api/generated/model';
import {
  getGetSettingsQueryKey,
  putSettings,
  useGetSettings,
  usePostLocalDataClear
} from '../api/generated/settings/settings';
import { useGetUpdate } from '../api/generated/update/update';
import { PUSH_FALLBACK_MS } from '../realtime';

export function Settings() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const settings = useGetSettings();
  const bot = useGetBotStatus({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const update = useGetUpdate();
  const openHelp = usePostHelpOpenTarget();

  const [language, setLanguage] = useState('en');
  const [verboseActivity, setVerboseActivity] = useState(false);
  const [notificationsEnabled, setNotificationsEnabled] = useState(true);
  const [keepRunningOnClose, setKeepRunningOnClose] = useState(true);
  const [clearStep, setClearStep] = useState(0);

  // Seed the editable form from the fetched settings whenever a new snapshot arrives (adjust-state-during-render).
  const [syncedFrom, setSyncedFrom] = useState<SettingsResponse | undefined>(undefined);
  if (settings.data && settings.data !== syncedFrom) {
    setSyncedFrom(settings.data);
    setLanguage(settings.data.language);
    setVerboseActivity(settings.data.verboseActivity);
    setNotificationsEnabled(settings.data.notificationsEnabled);
    setKeepRunningOnClose(settings.data.keepRunningOnClose);
  }

  const save = useAutosave(
    () =>
      putSettings({
        language,
        verboseActivity,
        notificationsEnabled,
        keepRunningOnClose,
        activityCollapsed: settings.data?.activityCollapsed ?? false
      }),
    [getGetSettingsQueryKey()]
  );

  const dryRun = usePostBotDryRun({
    mutation: { onSuccess: () => queryClient.invalidateQueries({ queryKey: getGetBotStatusQueryKey() }) }
  });

  const clearData = usePostLocalDataClear({ mutation: { onSuccess: () => window.location.reload() } });

  return (
    <Page title={t('settings.title')} description={t('settings.subtitle')}>
      <div className="mx-auto max-w-2xl space-y-6">
        <Panel title={t('settings.app.title')} icon={<IconGauge className="h-4 w-4" />}>
          {/* The save replaces the whole settings object, so a form seeded from defaults instead of the stored values
              would write those defaults over every choice the user had made the moment they touched one control. */}
          {settings.isPending ? (
            <div className="flex justify-center py-6">
              <Spinner className="h-5 w-5" />
            </div>
          ) : settings.isError && !settings.data ? (
            <LoadError error={settings.error} onRetry={() => settings.refetch()} />
          ) : (
            <div className="space-y-5">
              <Field label={t('settings.language')} hint={t('settings.languageHint')}>
                {(id) => (
                  <Select
                    id={id}
                    value={language}
                    onChange={(event) => {
                      setLanguage(event.target.value);
                      save.queue();
                    }}
                  >
                    <option value="en">English</option>
                  </Select>
                )}
              </Field>
              <label className="flex items-start gap-2.5 rounded-md bg-surface-muted px-3 py-2.5">
                <input
                  type="checkbox"
                  checked={notificationsEnabled}
                  onChange={(event) => {
                    setNotificationsEnabled(event.target.checked);
                    save.queue();
                  }}
                  className="mt-[3px] h-3.5 w-3.5 shrink-0 accent-primary"
                />
                <span className="min-w-0">
                  <span className="block text-sm font-medium text-ink">{t('settings.notifications.title')}</span>
                  <span className="block text-xs text-muted">
                    {notificationsEnabled ? t('settings.notifications.onHint') : t('settings.notifications.offHint')}
                  </span>
                </span>
              </label>
              {settings.data?.traySupported && (
                <label className="flex items-start gap-2.5 rounded-md bg-surface-muted px-3 py-2.5">
                  <input
                    type="checkbox"
                    checked={keepRunningOnClose}
                    onChange={(event) => {
                      setKeepRunningOnClose(event.target.checked);
                      save.queue();
                    }}
                    className="mt-[3px] h-3.5 w-3.5 shrink-0 accent-primary"
                  />
                  <span className="min-w-0">
                    <span className="block text-sm font-medium text-ink">{t('settings.keepRunningOnClose.title')}</span>
                    <span className="block text-xs text-muted">
                      {keepRunningOnClose
                        ? t('settings.keepRunningOnClose.onHint')
                        : t('settings.keepRunningOnClose.offHint')}
                    </span>
                  </span>
                </label>
              )}
              <label className="flex items-start gap-2.5 rounded-md bg-surface-muted px-3 py-2.5">
                <input
                  type="checkbox"
                  checked={verboseActivity}
                  onChange={(event) => {
                    setVerboseActivity(event.target.checked);
                    save.queue();
                  }}
                  className="mt-[3px] h-3.5 w-3.5 shrink-0 accent-primary"
                />
                <span className="min-w-0">
                  <span className="block text-sm font-medium text-ink">{t('settings.verboseActivity.title')}</span>
                  <span className="block text-xs text-muted">{t('settings.verboseActivity.description')}</span>
                </span>
              </label>
              <AutosaveError state={save} />
            </div>
          )}
        </Panel>

        <DeviceBackupPanel />

        {bot.data?.canToggleDryRun && (
          <Panel
            title={t('settings.dryRun.title')}
            description={t('settings.dryRun.description')}
            icon={<IconPower className="h-4 w-4" />}
          >
            <DryRunToggle
              dryRun={bot.data.dryRun}
              pending={dryRun.isPending}
              onToggle={() => dryRun.mutate({ data: { enabled: !bot.data!.dryRun } })}
            />
          </Panel>
        )}

        <Panel
          title={t('settings.danger.title')}
          description={t('settings.danger.description')}
          icon={<IconTrash className="h-4 w-4 text-danger" />}
        >
          {clearStep === 0 && (
            <Button size="sm" variant="danger" onClick={() => setClearStep(1)}>
              <IconTrash className="h-4 w-4" />
              {t('settings.danger.clear')}
            </Button>
          )}
          {clearStep === 1 && (
            <div className="space-y-3 rounded-md border border-danger-soft bg-danger-soft/40 p-4">
              <p className="text-sm font-medium text-danger">{t('settings.danger.confirmTitle')}</p>
              <p className="text-xs text-muted">{t('settings.danger.confirmBody')}</p>
              <div className="flex items-center gap-3 pt-1">
                <Button size="sm" variant="danger" onClick={() => setClearStep(2)}>
                  {t('settings.danger.confirmContinue')}
                </Button>
                <Button size="sm" variant="ghost" onClick={() => setClearStep(0)}>
                  {t('settings.danger.cancel')}
                </Button>
              </div>
            </div>
          )}
          {clearStep === 2 && (
            <div className="space-y-3 rounded-md border border-danger bg-danger-soft/60 p-4">
              <p className="text-sm font-semibold text-danger">{t('settings.danger.confirm2Title')}</p>
              <p className="text-xs text-muted">{t('settings.danger.confirm2Body')}</p>
              <div className="flex items-center gap-3 pt-1">
                <Button size="sm" variant="danger" onClick={() => clearData.mutate()} disabled={clearData.isPending}>
                  {t('settings.danger.confirm')}
                </Button>
                <Button size="sm" variant="ghost" onClick={() => setClearStep(0)} disabled={clearData.isPending}>
                  {t('settings.danger.cancel')}
                </Button>
              </div>
              {clearData.isError && <p className="text-sm text-danger">{(clearData.error as Error).message}</p>}
            </div>
          )}
        </Panel>

        {/* Plain text, not a panel: these are references, not settings, and a card at the foot of the page
            reads as one more thing to configure. */}
        <div className="-mb-2 text-center text-xs text-muted lg:-mb-4">
          <div className="flex flex-wrap items-center justify-center gap-x-4 gap-y-1">
            {(['docs', 'faq', 'support'] as const).map((target) => (
              <button
                key={target}
                type="button"
                onClick={() => openHelp.mutate({ target })}
                disabled={openHelp.isPending}
                className="transition-colors hover:text-ink disabled:opacity-50"
              >
                {t(`settings.help.${target}`)}
              </button>
            ))}
            {update.data?.current && <span className="tabular-nums">v{shortVersion(update.data.current)}</span>}
          </div>
          {openHelp.isError && <p className="mt-1.5 text-danger">{t('settings.help.unavailable')}</p>}
        </div>
      </div>
    </Page>
  );
}

// Same three segments the sidebar shows: the fourth is the build number, and two places quoting the same
// version differently is how a support conversation goes wrong.
function shortVersion(version: string): string {
  return version.split('.').slice(0, 3).join('.');
}
