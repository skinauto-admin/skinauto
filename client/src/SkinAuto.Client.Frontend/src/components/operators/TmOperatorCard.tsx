import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { getGetBotStatusQueryKey } from '../../api/generated/bot/bot';
import type { OperatorResponse } from '../../api/generated/model';
import {
  getGetOperatorsQueryKey,
  getGetOperatorsSteamQueryKey,
  putOperatorsTm,
  usePutOperatorsTmCredentials
} from '../../api/generated/operators/operators';
import { getGetSettingsQueryKey } from '../../api/generated/settings/settings';
import { useAutosave } from '../../autosave';
import { formatMoney } from '../../money';
import { IconCheck, IconPlug } from '../icons';
import { Button } from '../ui/Button';
import { Field, Input } from '../ui/Field';
import { StatusPill } from '../ui/StatusPill';
import {
  EffectiveInterval,
  OperatorCard,
  OperatorSection,
  OperatorStatusPill,
  VenueActivityBadge,
  VenueCurrency
} from './OperatorCard';
import { OperatorProblems } from './OperatorProblems';
import { AutosaveError } from '../ui/AutosaveError';
// Everything a venue's own settings can move: the card's row, the sidebar's ready count, bot state and the balance.
const Invalidates = [
  getGetOperatorsQueryKey(),
  getGetOperatorsSteamQueryKey(),
  getGetSettingsQueryKey(),
  getGetBotStatusQueryKey()
];

// market.csgo.com's own card: its API key field and its readiness copy, not a generic form driven by a shape flag.
export function TmOperatorCard({
  operator,
  open,
  onToggle
}: {
  operator: OperatorResponse;
  open: boolean;
  onToggle: () => void;
}) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const [apiKey, setApiKey] = useState('');
  const [pollInterval, setPollInterval] = useState(operator.pollIntervalSeconds);
  const [liveFeedEnabled, setLiveFeedEnabled] = useState(operator.liveFeedEnabled);

  // Re-seed the draft whenever a fresh row arrives (adjust-state-during-render), so a save is reflected back.
  const [syncedFrom, setSyncedFrom] = useState(operator);
  if (operator !== syncedFrom) {
    setSyncedFrom(operator);
    setPollInterval(operator.pollIntervalSeconds);
    setLiveFeedEnabled(operator.liveFeedEnabled);
  }

  const refresh = () => Promise.all(Invalidates.map((queryKey) => queryClient.invalidateQueries({ queryKey })));

  const save = useAutosave(
    () => putOperatorsTm({ pollIntervalSeconds: pollInterval, liveFeedEnabled, enabled: operator.enabled }),
    Invalidates
  );
  const saveKey = usePutOperatorsTmCredentials({
    mutation: {
      onSuccess: async () => {
        setApiKey('');
        await refresh();
      }
    }
  });

  const configured = operator.status !== 'not_set_up';
  const balance =
    operator.balance != null && operator.currency
      ? `${formatMoney(operator.balance, operator.currency)} · ${operator.currency.toUpperCase()}`
      : null;
  const problem =
    operator.problems.length > 0
      ? t(operator.problems[0].messageKey, {
          defaultValue: operator.problems[0].message,
          detail: operator.problems[0].detail
        })
      : null;
  // Said on the head so a waiting rule is readable without opening Selling: nothing is wrong, and a user who cannot see
  // that reads an idle-looking row as a broken one.
  const waiting =
    operator.waitingForLock > 0 ? t('operators.waitingForLock', { count: operator.waitingForLock }) : null;

  return (
    <OperatorCard
      name={t('operators.tm.name')}
      icon={<IconPlug className="h-4 w-4" />}
      pill={<OperatorStatusPill status={operator.status} />}
      aside={<VenueActivityBadge operator={operator} />}
      summary={problem ?? ([balance, waiting].filter(Boolean).join(' · ') || t('operators.tm.description'))}
      open={open}
      onToggle={onToggle}
    >
      {operator.problems.length > 0 && <OperatorProblems problems={operator.problems} />}

      <OperatorSection title={t('operators.credentials')}>
        {configured && <StatusPill tone="positive">{t('operators.tm.apiKeySet')}</StatusPill>}
        <Field label={t('operators.tm.apiKey')} hint={t('operators.tm.apiKeyHint')}>
          {(id) => (
            <Input
              id={id}
              type="password"
              autoComplete="off"
              placeholder={t('operators.tm.apiKeyPlaceholder')}
              value={apiKey}
              onChange={(event) => setApiKey(event.target.value)}
              onEnter={() => !saveKey.isPending && apiKey.length > 0 && saveKey.mutate({ data: { apiKey } })}
            />
          )}
        </Field>
        <div className="flex items-center gap-3">
          <Button
            size="sm"
            onClick={() => saveKey.mutate({ data: { apiKey } })}
            disabled={saveKey.isPending || apiKey.length === 0}
          >
            {t('operators.tm.saveKey')}
          </Button>
          {saveKey.isSuccess && (
            <span className="inline-flex items-center gap-1.5 text-sm text-primary">
              <IconCheck className="h-4 w-4" />
              {t('operators.saved')}
            </span>
          )}
          {saveKey.isError && <span className="text-sm text-danger">{(saveKey.error as Error).message}</span>}
        </div>
      </OperatorSection>

      <OperatorSection title={t('operators.settings')}>
        <Field label={t('operators.pollInterval')} hint={t('operators.pollIntervalHint')}>
          {(id) => (
            <Input
              id={id}
              type="number"
              min={1}
              value={pollInterval}
              onChange={(event) => {
                setPollInterval(Number(event.target.value));
                // A cleared or half-typed box is not a setting yet, and the venue would refuse it anyway.
                if (Number(event.target.value) >= 1) {
                  save.queue();
                }
              }}
            />
          )}
        </Field>
        <EffectiveInterval operator={operator} />
        {operator.supportsLiveFeed && (
          <label className="flex items-start gap-2.5 rounded-md bg-surface-muted px-3 py-2.5">
            <input
              type="checkbox"
              checked={liveFeedEnabled}
              onChange={(event) => {
                setLiveFeedEnabled(event.target.checked);
                save.queue();
              }}
              className="mt-[3px] h-3.5 w-3.5 shrink-0 accent-primary"
            />
            <span className="min-w-0">
              <span className="block text-sm font-medium text-ink">{t('operators.liveFeed')}</span>
              <span className="block text-xs text-muted">
                {liveFeedEnabled ? t('operators.liveFeedOnHint') : t('operators.liveFeedOffHint')}
              </span>
            </span>
          </label>
        )}
        <Field label={t('operators.currency')} hint={t('operators.currencyHint')}>
          {(id) => (
            <div
              id={id}
              className="flex h-9 items-center rounded-control border border-border bg-surface-muted px-3 text-sm text-muted"
            >
              <VenueCurrency operator={operator} />
            </div>
          )}
        </Field>
        <AutosaveError state={save} />
      </OperatorSection>
    </OperatorCard>
  );
}
