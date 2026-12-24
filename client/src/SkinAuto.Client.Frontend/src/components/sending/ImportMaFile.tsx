import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { getGetSteamStatusQueryKey, postSteamAuthenticatorImport } from '../../api/generated/steam/steam';
import { IconAlertTriangle, IconKey } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { Field, Input } from '../ui/Field';
import { FilePicker } from '../ui/FilePicker';
import { RiskConsent } from './RiskConsent';

interface MaFile {
  file: File;
  text: string;
  // SDA writes a plain maFile as JSON and an encrypted one as bare base64.
  encrypted: boolean;
}

export function ImportMaFile({ onCancel }: { onCancel: () => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const [maFile, setMaFile] = useState<MaFile | null>(null);
  const [manifest, setManifest] = useState<File | null>(null);
  const [passphrase, setPassphrase] = useState('');
  const [consented, setConsented] = useState(false);

  const pick = async (file: File | null) => {
    if (!file) {
      setMaFile(null);
      return;
    }
    const text = await file.text();
    setMaFile({ file, text, encrypted: !text.trimStart().startsWith('{') });
  };

  const importMaFile = useMutation({
    mutationFn: async ({ file, text, encrypted }: MaFile) =>
      postSteamAuthenticatorImport(
        encrypted && manifest
          ? { maFile: text, fileName: file.name, manifest: await manifest.text(), passphrase }
          : { maFile: text, fileName: file.name, manifest: null, passphrase: null }
      ),
    onSuccess: (status) => queryClient.setQueryData(getGetSteamStatusQueryKey(), status)
  });

  const ready = !!maFile && consented && (!maFile.encrypted || (!!manifest && passphrase.length > 0));

  return (
    <Panel
      title={t('sending.import.title')}
      description={t('sending.import.description')}
      icon={<IconKey className="h-4 w-4" />}
    >
      <div className="space-y-4">
        <Field label={t('sending.import.file')} hint={t('sending.import.fileHint')}>
          {(id) => (
            <FilePicker
              id={id}
              file={maFile?.file ?? null}
              chooseLabel={t('sending.import.choose')}
              emptyLabel={t('sending.import.noFile')}
              onChange={(file) => void pick(file)}
            />
          )}
        </Field>
        {maFile?.encrypted && (
          <>
            <p className="text-sm text-muted">{t('sending.import.encrypted')}</p>
            <Field label={t('sending.import.manifest')}>
              {(id) => (
                <FilePicker
                  id={id}
                  file={manifest}
                  accept=".json"
                  chooseLabel={t('sending.import.chooseManifest')}
                  emptyLabel={t('sending.import.noFile')}
                  onChange={setManifest}
                />
              )}
            </Field>
            <Field label={t('sending.import.passphrase')}>
              {(id) => (
                <Input
                  id={id}
                  type="password"
                  inputSize="sm"
                  value={passphrase}
                  onChange={(event) => setPassphrase(event.target.value)}
                />
              )}
            </Field>
          </>
        )}
        <div className="flex gap-2 rounded-control border border-warning/40 bg-warning-soft p-3 text-sm text-warning">
          <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
          <span>{t('sending.import.sharedWarning')}</span>
        </div>
        <RiskConsent checked={consented} onChange={setConsented} />
        <div className="flex items-center gap-2">
          <Button
            size="sm"
            onClick={() => maFile && importMaFile.mutate(maFile)}
            disabled={!ready || importMaFile.isPending}
          >
            {importMaFile.isPending ? t('sending.import.importing') : t('sending.import.submit')}
          </Button>
          <Button size="sm" variant="ghost" onClick={onCancel} disabled={importMaFile.isPending}>
            {t('sending.import.cancel')}
          </Button>
        </div>
        {importMaFile.isError && <p className="text-sm text-danger">{(importMaFile.error as Error).message}</p>}
      </div>
    </Panel>
  );
}
