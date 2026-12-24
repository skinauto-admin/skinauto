import { useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { getGetSteamStatusQueryKey, usePostSteamUnlink } from '../../api/generated/steam/steam';
import { IconShield } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { SteamIdentity } from './SteamIdentity';

export function ConnectedPanel({
  steamId,
  profileName,
  avatarUrl
}: {
  steamId?: string | null;
  profileName?: string | null;
  avatarUrl?: string | null;
}) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const disconnect = usePostSteamUnlink({
    mutation: { onSuccess: (next) => queryClient.setQueryData(getGetSteamStatusQueryKey(), next) }
  });

  return (
    <Panel
      title={t('sending.connect.connectedTitle')}
      icon={<IconShield className="h-4 w-4" />}
      action={
        <Button size="sm" variant="ghost" onClick={() => disconnect.mutate()} disabled={disconnect.isPending}>
          {disconnect.isPending ? t('sending.connect.disconnecting') : t('sending.connect.disconnect')}
        </Button>
      }
    >
      <div className="space-y-3">
        {steamId && (
          <SteamIdentity
            steamId={steamId}
            profileName={profileName}
            avatarUrl={avatarUrl}
            statusLabel={t('sending.status.connected')}
          />
        )}
        <p className="text-sm text-muted">{t('sending.connect.connectedBody')}</p>
      </div>
    </Panel>
  );
}
