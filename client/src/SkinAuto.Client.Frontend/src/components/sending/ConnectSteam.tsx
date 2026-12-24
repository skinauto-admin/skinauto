import { useQueryClient } from '@tanstack/react-query';
import { QRCodeSVG } from 'qrcode.react';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { getGetSettingsQueryKey } from '../../api/generated/settings/settings';
import {
  getGetSteamLoginPollQueryKey,
  getGetSteamStatusQueryKey,
  useGetSteamLoginPoll,
  usePostSteamLoginCredentials,
  usePostSteamLoginGuardCode,
  usePostSteamLoginQr
} from '../../api/generated/steam/steam';
import { IconShield } from '../icons';
import { Button } from '../ui/Button';
import { Panel } from '../ui/Card';
import { Field, Input } from '../ui/Field';
import { Spinner } from '../ui/Spinner';
import { cn } from '../ui/utils';
import { STEAM_GUARD } from './steamGuard';

type Tab = 'qr' | 'credentials';

const CODE_GUARDS: number[] = [STEAM_GUARD.emailCode, STEAM_GUARD.deviceCode];

export function ConnectSteam() {
  const { t } = useTranslation();
  return (
    <Panel
      title={t('sending.connect.title')}
      description={t('sending.connect.description')}
      icon={<IconShield className="h-4 w-4" />}
    >
      <ConnectSteamBody />
    </Panel>
  );
}

export function ConnectSteamBody() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const [tab, setTab] = useState<Tab>('qr');
  const [account, setAccount] = useState('');
  const [password, setPassword] = useState('');
  const [guardChannel, setGuardChannel] = useState<number | null>(null);
  const [guardCode, setGuardCode] = useState('');
  const [awaitingApproval, setAwaitingApproval] = useState(false);

  // Drops any stale poll result so a completed/expired attempt from a previous QR or the other tab can't bleed
  // through the shared query cache into a fresh attempt.
  const resetFlow = () => {
    setGuardChannel(null);
    setGuardCode('');
    setAwaitingApproval(false);
    queryClient.removeQueries({ queryKey: getGetSteamLoginPollQueryKey() });
  };

  const switchTab = (next: Tab) => {
    setTab(next);
    resetFlow();
  };

  const beginQr = usePostSteamLoginQr();
  const beginCredentials = usePostSteamLoginCredentials({
    mutation: {
      onSuccess: (challenge) => {
        const codeChannel = challenge.guards.find((g) => CODE_GUARDS.includes(g));
        if (codeChannel != null) {
          setGuardChannel(codeChannel);
        } else {
          setAwaitingApproval(true);
        }
      }
    }
  });
  const submitGuard = usePostSteamLoginGuardCode({ mutation: { onSuccess: () => setAwaitingApproval(true) } });

  // Poll only while an attempt is genuinely live: a generated QR or a submitted-credentials session. Once Steam
  // reports completed/expired we stop refetching (refetchInterval → false) so it never loops on a dead attempt.
  const pollActive = tab === 'qr' ? beginQr.data != null : awaitingApproval;

  const poll = useGetSteamLoginPoll({
    query: {
      enabled: pollActive,
      refetchInterval: (query) =>
        query.state.data?.completed || query.state.data?.expired || query.state.data?.refused ? false : 2500
    }
  });

  // Both end the attempt, and both leave the user on the same screen with a reason and a way to start again.
  const expired = poll.data?.expired ?? false;
  const refused = poll.data?.refused ?? null;
  const dead = expired || refused != null;

  useEffect(() => {
    if (poll.data?.completed) {
      void queryClient.invalidateQueries({ queryKey: getGetSteamStatusQueryKey() });
      void queryClient.invalidateQueries({ queryKey: getGetSettingsQueryKey() });
    }
  }, [poll.data?.completed, queryClient]);

  const generateQr = () => {
    resetFlow();
    beginQr.mutate();
  };

  const canSubmitCredentials = !beginCredentials.isPending && account.length > 0 && password.length > 0;
  const canSubmitGuard = !submitGuard.isPending && guardCode.length > 0;
  const submitCredentials = () => canSubmitCredentials && beginCredentials.mutate({ data: { account, password } });
  const submitGuardCode = () =>
    canSubmitGuard && submitGuard.mutate({ data: { channel: guardChannel ?? STEAM_GUARD.emailCode, code: guardCode } });

  return (
    <div className="space-y-4">
      <div role="tablist" className="inline-flex rounded-control border border-border bg-surface-muted p-1">
        <TabButton active={tab === 'qr'} onClick={() => switchTab('qr')}>
          {t('sending.wizard.login.qrTab')}
        </TabButton>
        <TabButton active={tab === 'credentials'} onClick={() => switchTab('credentials')}>
          {t('sending.wizard.login.credentialsTab')}
        </TabButton>
      </div>

      {tab === 'qr' ? (
        <div className="space-y-3">
          {dead ? (
            <>
              <p className={refused ? 'text-sm text-danger' : 'text-sm text-warning'}>
                {refused ?? t('sending.wizard.login.qrExpired')}
              </p>
              <Button size="sm" variant="secondary" onClick={generateQr} disabled={beginQr.isPending}>
                {t('sending.wizard.login.qrRefresh')}
              </Button>
            </>
          ) : beginQr.data ? (
            <>
              <p className="text-sm text-muted">{t('sending.wizard.login.qrHint')}</p>
              <div className="flex w-fit items-center justify-center rounded-card border border-border bg-surface p-4">
                <QRCodeSVG value={beginQr.data.challengeUrl} size={180} />
              </div>
              <div className="flex items-center gap-2 text-xs text-muted">
                <Spinner className="h-3.5 w-3.5" />
                {t('sending.wizard.login.qrWaiting')}
              </div>
              <Button size="xs" variant="ghost" onClick={generateQr} disabled={beginQr.isPending}>
                {t('sending.wizard.login.qrRefresh')}
              </Button>
            </>
          ) : (
            <>
              <p className="text-sm text-muted">{t('sending.wizard.login.qrHint')}</p>
              <Button size="sm" onClick={generateQr} disabled={beginQr.isPending}>
                {beginQr.isPending ? t('sending.wizard.login.qrGenerating') : t('sending.wizard.login.qrGenerate')}
              </Button>
              {beginQr.isError && <p className="text-sm text-danger">{beginQr.error.message}</p>}
            </>
          )}
        </div>
      ) : (
        <div className="space-y-3">
          {dead ? (
            <>
              <p className={refused ? 'text-sm text-danger' : 'text-sm text-warning'}>
                {refused ?? t('sending.wizard.login.qrExpired')}
              </p>
              <Button size="sm" variant="secondary" onClick={resetFlow}>
                {t('sending.wizard.login.qrRefresh')}
              </Button>
            </>
          ) : guardChannel == null && !awaitingApproval ? (
            <>
              <Field label={t('sending.wizard.login.account')}>
                {(id) => (
                  <Input
                    id={id}
                    inputSize="sm"
                    value={account}
                    onChange={(e) => setAccount(e.target.value)}
                    onEnter={submitCredentials}
                  />
                )}
              </Field>
              <Field label={t('sending.wizard.login.password')}>
                {(id) => (
                  <Input
                    id={id}
                    type="password"
                    inputSize="sm"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    onEnter={submitCredentials}
                  />
                )}
              </Field>
              <Button size="sm" onClick={submitCredentials} disabled={!canSubmitCredentials}>
                {beginCredentials.isPending ? t('sending.wizard.login.waiting') : t('sending.wizard.login.submit')}
              </Button>
              {beginCredentials.isError && <p className="text-sm text-danger">{beginCredentials.error.message}</p>}
            </>
          ) : guardChannel != null ? (
            <>
              <Field label={t('sending.wizard.login.guardCode')} hint={t('sending.wizard.login.guardHint')}>
                {(id) => (
                  <Input
                    id={id}
                    inputSize="sm"
                    value={guardCode}
                    onChange={(e) => setGuardCode(e.target.value)}
                    onEnter={submitGuardCode}
                  />
                )}
              </Field>
              <Button size="sm" onClick={submitGuardCode} disabled={!canSubmitGuard}>
                {t('sending.wizard.login.guardSubmit')}
              </Button>
              {submitGuard.isError && <p className="text-sm text-danger">{submitGuard.error.message}</p>}
            </>
          ) : (
            <div className="flex items-center gap-2 text-sm text-muted">
              <Spinner className="h-4 w-4" />
              {t('sending.wizard.login.qrWaiting')}
            </div>
          )}
        </div>
      )}
    </div>
  );
}

function TabButton({ active, onClick, children }: { active: boolean; onClick: () => void; children: React.ReactNode }) {
  return (
    <button
      type="button"
      role="tab"
      aria-selected={active}
      onClick={onClick}
      className={cn(
        'rounded-[7px] px-3 py-1.5 text-sm font-medium transition-colors',
        active ? 'bg-surface text-ink shadow-soft' : 'text-muted hover:text-ink'
      )}
    >
      {children}
    </button>
  );
}
