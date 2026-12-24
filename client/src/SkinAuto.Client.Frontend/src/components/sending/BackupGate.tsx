import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { exportBackup as downloadBackup } from '../../api/fileTransfer';
import {
  getGetSteamStatusQueryKey,
  useGetSteamRevocationCode,
  usePostSteamBackupsAck
} from '../../api/generated/steam/steam';
import { BACKUP_FILENAME, saveBlob } from '../backup/backupFiles';
import { IconAlertTriangle, IconCheck, IconKey, IconUpload } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { Field, Input } from '../ui/Field';

export function BackupGate() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [revealed, setRevealed] = useState(false);
  const [savedRevocation, setSavedRevocation] = useState(false);
  const [exported, setExported] = useState(false);
  const [passphrase, setPassphrase] = useState('');

  const revocation = useGetSteamRevocationCode({ query: { enabled: revealed } });

  const exportBackup = useMutation({
    mutationFn: () => saveBlob(() => downloadBackup(passphrase), BACKUP_FILENAME),
    onSuccess: (saved) => {
      if (saved) {
        setPassphrase('');
        setExported(true);
      }
    }
  });

  const finish = usePostSteamBackupsAck({
    mutation: { onSuccess: (status) => queryClient.setQueryData(getGetSteamStatusQueryKey(), status) }
  });

  return (
    <Panel
      title={t('sending.backups.title')}
      description={t('sending.backups.description')}
      icon={<IconAlertTriangle className="h-4 w-4" />}
    >
      <div className="space-y-6">
        <section className="space-y-2">
          <h3 className="text-sm font-semibold text-ink">{t('sending.backups.revocationTitle')}</h3>
          <p className="text-xs text-muted">{t('sending.backups.revocationHint')}</p>
          {revealed ? (
            <p className="flex items-center gap-2 rounded-control border border-border bg-surface-muted px-3 py-2 font-mono text-sm text-ink">
              <IconKey className="h-4 w-4 text-primary" />
              {revocation.data?.code ?? '…'}
            </p>
          ) : (
            <Button size="sm" variant="secondary" onClick={() => setRevealed(true)}>
              {t('sending.backups.reveal')}
            </Button>
          )}
          <label className="flex items-center gap-2 text-sm text-ink">
            <input
              type="checkbox"
              checked={savedRevocation}
              disabled={!revealed}
              onChange={(event) => setSavedRevocation(event.target.checked)}
            />
            {t('sending.backups.savedRevocation')}
          </label>
        </section>

        <section className="space-y-3">
          <div>
            <h3 className="text-sm font-semibold text-ink">{t('sending.backups.bundleTitle')}</h3>
            <p className="text-xs text-muted">{t('sending.backups.bundleHint')}</p>
          </div>
          <Field label={t('backup.passphrase')} hint={t('backup.passphraseHint')}>
            {(id) => (
              <Input
                id={id}
                type="password"
                inputSize="sm"
                autoComplete="off"
                value={passphrase}
                onChange={(event) => setPassphrase(event.target.value)}
                onEnter={() => !exportBackup.isPending && passphrase.length > 0 && exportBackup.mutate()}
              />
            )}
          </Field>
          <div className="flex items-center gap-3">
            <Button
              size="sm"
              variant="secondary"
              onClick={() => exportBackup.mutate()}
              disabled={exportBackup.isPending || passphrase.length === 0}
            >
              <IconUpload className="h-4 w-4" />
              {exportBackup.isPending ? t('backup.exporting') : t('backup.export')}
            </Button>
            {exported && (
              <span className="inline-flex items-center gap-1.5 text-sm text-primary">
                <IconCheck className="h-4 w-4" />
                {t('backup.exported')}
              </span>
            )}
            {exportBackup.isError && (
              <span className="text-sm text-danger">{(exportBackup.error as Error).message}</span>
            )}
          </div>
        </section>

        <div className="flex items-center gap-3 border-t border-border pt-4">
          <Button
            size="sm"
            onClick={() => finish.mutate()}
            disabled={!savedRevocation || !exported || finish.isPending}
          >
            {t('sending.backups.finish')}
          </Button>
          <span className="text-xs text-muted">{t('sending.backups.finishHint')}</span>
        </div>
      </div>
    </Panel>
  );
}
