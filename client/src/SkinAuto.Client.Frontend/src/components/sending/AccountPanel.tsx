import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { getGetSteamStatusQueryKey, usePostSteamUnlink } from '../../api/generated/steam/steam';
import type { SteamStatusResponse } from '../../api/generated/model';
import { IconShield } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import { LoginCode } from './LoginCode';
import { SteamIdentity } from './SteamIdentity';

export function AccountPanel({ status }: { status: SteamStatusResponse }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [confirming, setConfirming] = useState(false);

  const unlink = usePostSteamUnlink({
    mutation: {
      onSuccess: (next) => {
        setConfirming(false);
        queryClient.setQueryData(getGetSteamStatusQueryKey(), next);
      }
    }
  });

  return (
    <Panel
      title={t('sending.account.title')}
      icon={<IconShield className="h-4 w-4" />}
      action={
        <Button size="sm" variant="dangerOutline" onClick={() => setConfirming(true)} disabled={unlink.isPending}>
          {unlink.isPending ? t('sending.account.unlinking') : t('sending.account.unlink')}
        </Button>
      }
    >
      <div className="space-y-6">
        <SteamIdentity
          steamId={status.steamId}
          profileName={status.profileName}
          avatarUrl={status.avatarUrl}
          statusLabel={t('sending.status.linked')}
        />

        <LoginCode />
      </div>

      <ConfirmDialog
        open={confirming}
        title={t('sending.account.unlinkConfirmTitle')}
        body={t('sending.account.unlinkConfirm')}
        confirmLabel={t('sending.account.unlinkConfirmAction')}
        pending={unlink.isPending}
        onConfirm={() => unlink.mutate()}
        onClose={() => setConfirming(false)}
      />
    </Panel>
  );
}
