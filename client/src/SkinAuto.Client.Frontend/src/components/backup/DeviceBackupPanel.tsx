import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { exportBackup as downloadBackup } from '../../api/fileTransfer';
import { postBackupImport } from '../../api/generated/backup/backup';
import { IconArchive, IconCheck, IconDownload, IconUpload } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { Field, Input } from '../ui/Field';
import { FilePicker } from '../ui/FilePicker';
import { BACKUP_EXTENSION, BACKUP_FILENAME, fileToBase64, saveBlob } from './backupFiles';

function ExportSection() {
  const { t } = useTranslation();
  const [passphrase, setPassphrase] = useState('');
  const [saved, setSaved] = useState(false);

  const exportBackup = useMutation({
    mutationFn: () => saveBlob(() => downloadBackup(passphrase), BACKUP_FILENAME),
    onMutate: () => setSaved(false),
    onSuccess: (written) => {
      // saveBlob returns false when the user cancels the native Save dialog — no confirmation in that case.
      if (written) {
        setPassphrase('');
        setSaved(true);
      }
    }
  });

  return (
    <section className="space-y-3">
      <div>
        <div className="flex items-center gap-2 text-sm font-medium text-ink">
          <IconUpload className="h-4 w-4 text-primary" />
          {t('backup.exportTitle')}
        </div>
        <p className="mt-0.5 text-xs text-muted">{t('backup.exportHint')}</p>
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
        {saved && (
          <span className="inline-flex items-center gap-1.5 text-sm text-primary">
            <IconCheck className="h-4 w-4" />
            {t('backup.exported')}
          </span>
        )}
        {exportBackup.isError && <span className="text-sm text-danger">{(exportBackup.error as Error).message}</span>}
      </div>
    </section>
  );
}

function ImportSection() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [passphrase, setPassphrase] = useState('');
  const [file, setFile] = useState<File | null>(null);

  const importBackup = useMutation({
    mutationFn: async () => {
      if (!file) {
        throw new Error(t('backup.fileRequired'));
      }
      return postBackupImport({ passphrase, backup: await fileToBase64(file) });
    },
    onSuccess: () => {
      setPassphrase('');
      setFile(null);
      // Everything, not just Steam: an import can add profiles and switches to the first one it restored, so the profile
      // list - and every screen read under the old profile - is stale until it refetches.
      void queryClient.invalidateQueries();
    }
  });

  return (
    <section className="space-y-3 border-t border-border pt-5">
      <div>
        <div className="flex items-center gap-2 text-sm font-medium text-ink">
          <IconDownload className="h-4 w-4 text-primary" />
          {t('backup.importTitle')}
        </div>
        <p className="mt-0.5 text-xs text-muted">{t('backup.importHint')}</p>
      </div>
      <Field label={t('backup.file')}>
        {(id) => (
          <FilePicker
            id={id}
            file={file}
            accept={BACKUP_EXTENSION}
            chooseLabel={t('backup.choose')}
            emptyLabel={t('backup.noFile')}
            onChange={setFile}
          />
        )}
      </Field>
      <Field label={t('backup.passphrase')}>
        {(id) => (
          <Input
            id={id}
            type="password"
            inputSize="sm"
            value={passphrase}
            onChange={(event) => setPassphrase(event.target.value)}
            onEnter={() => !importBackup.isPending && !!file && passphrase.length > 0 && importBackup.mutate()}
          />
        )}
      </Field>
      <div className="flex items-center gap-3">
        <Button
          size="sm"
          onClick={() => importBackup.mutate()}
          disabled={importBackup.isPending || !file || passphrase.length === 0}
        >
          {importBackup.isPending ? t('backup.importing') : t('backup.import')}
        </Button>
        {importBackup.isError && <span className="text-sm text-danger">{(importBackup.error as Error).message}</span>}
      </div>
    </section>
  );
}

export function DeviceBackupPanel() {
  const { t } = useTranslation();
  return (
    <Panel title={t('backup.title')} description={t('backup.description')} icon={<IconArchive className="h-4 w-4" />}>
      <div className="space-y-5">
        <ExportSection />
        <ImportSection />
      </div>
    </Panel>
  );
}
