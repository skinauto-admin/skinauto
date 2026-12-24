import { useTranslation } from 'react-i18next';
import { useGetBotStatus } from '../api/generated/bot/bot';
import { useGetSteamStatus } from '../api/generated/steam/steam';
import { Page } from '../components/Page';
import { SteamSection } from '../components/sending/SteamSection';
import { StatusPill } from '../components/ui/StatusPill';
import { PUSH_FALLBACK_MS } from '../realtime';

export function Steam() {
  const { t } = useTranslation();
  const status = useGetSteamStatus();
  const bot = useGetBotStatus({ query: { refetchInterval: PUSH_FALLBACK_MS } });

  const linked = status.data?.linked ?? false;
  const dryRun = bot.data?.dryRun ?? false;

  return (
    <Page
      title={t('steam.title')}
      description={t('steam.subtitle')}
      actions={linked && dryRun ? <StatusPill tone="warning">{t('steam.dryRunOn')}</StatusPill> : undefined}
    >
      <div className="mx-auto max-w-2xl space-y-6">
        <SteamSection />
      </div>
    </Page>
  );
}
