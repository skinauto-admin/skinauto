import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  getGetSteamStatusQueryKey,
  usePostSteamAuthenticatorAdd,
  usePostSteamAuthenticatorFinalize
} from '../../api/generated/steam/steam';
import { IconAlertTriangle, IconKey, IconShield } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { Field, Input } from '../ui/Field';
import { ImportMaFile } from './ImportMaFile';
import { RiskConsent } from './RiskConsent';

export function LinkAuthenticator() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const [started, setStarted] = useState(false);
  const [importing, setImporting] = useState(false);
  const [consented, setConsented] = useState(false);
  const [activationCode, setActivationCode] = useState('');

  const addAuthenticator = usePostSteamAuthenticatorAdd();
  const finalize = usePostSteamAuthenticatorFinalize({
    mutation: {
      onSuccess: (result) => {
        if (result.finalized) {
          void queryClient.invalidateQueries({ queryKey: getGetSteamStatusQueryKey() });
        }
      }
    }
  });

  // Coming back must mean starting over: the old error and a pre-ticked consent would skip re-reading the warning.
  const back = () => {
    setStarted(false);
    setConsented(false);
    addAuthenticator.reset();
  };

  if (importing) {
    return <ImportMaFile onCancel={() => setImporting(false)} />;
  }

  if (!started) {
    return (
      <Panel
        title={t('sending.link.title')}
        description={t('sending.link.description')}
        icon={<IconKey className="h-4 w-4" />}
      >
        <div className="flex flex-wrap items-center gap-2">
          <Button size="sm" variant="secondary" onClick={() => setStarted(true)}>
            {t('sending.link.start')}
          </Button>
          <Button size="sm" variant="ghost" onClick={() => setImporting(true)}>
            {t('sending.link.importStart')}
          </Button>
        </div>
      </Panel>
    );
  }

  return (
    <Panel
      title={t('sending.wizard.title')}
      description={t('sending.wizard.description')}
      icon={<IconKey className="h-4 w-4" />}
    >
      {!addAuthenticator.data ? (
        <div className="space-y-4">
          <div className="flex gap-2 rounded-control border border-warning/40 bg-warning-soft p-3 text-sm text-warning">
            <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
            <span>{t('sending.wizard.consent.hold')}</span>
          </div>
          <div className="flex gap-2 rounded-control border border-border bg-surface-muted p-3 text-sm text-ink-soft">
            <IconShield className="mt-0.5 h-4 w-4 shrink-0 text-muted" />
            <span>{t('sending.wizard.consent.existing')}</span>
          </div>
          <RiskConsent checked={consented} onChange={setConsented} />
          <div className="flex items-center gap-2">
            <Button
              size="sm"
              onClick={() => addAuthenticator.mutate()}
              disabled={!consented || addAuthenticator.isPending}
            >
              {t('sending.wizard.add.begin')}
            </Button>
            <Button size="sm" variant="ghost" onClick={back} disabled={addAuthenticator.isPending}>
              {t('sending.wizard.consent.back')}
            </Button>
          </div>
          {addAuthenticator.isError && <p className="text-sm text-danger">{addAuthenticator.error.message}</p>}
        </div>
      ) : (
        <div className="space-y-4">
          <p className="text-sm text-ink">
            {addAuthenticator.data.channel === 'sms'
              ? t('sending.wizard.add.sms', { hint: addAuthenticator.data.phoneHint })
              : t('sending.wizard.add.email')}
          </p>
          <Field label={t('sending.wizard.add.activationCode')}>
            {(id) => (
              <Input
                id={id}
                inputSize="sm"
                value={activationCode}
                onChange={(e) => setActivationCode(e.target.value)}
                onEnter={() =>
                  !finalize.isPending && activationCode.length > 0 && finalize.mutate({ data: { activationCode } })
                }
              />
            )}
          </Field>
          <Button
            size="sm"
            onClick={() => finalize.mutate({ data: { activationCode } })}
            disabled={finalize.isPending || activationCode.length === 0}
          >
            {t('sending.wizard.add.finalize')}
          </Button>
          {finalize.data?.finalized === false && (
            <p className="text-sm text-warning">{t('sending.wizard.add.retry')}</p>
          )}
          {finalize.isError && <p className="text-sm text-danger">{finalize.error.message}</p>}
        </div>
      )}
    </Panel>
  );
}
