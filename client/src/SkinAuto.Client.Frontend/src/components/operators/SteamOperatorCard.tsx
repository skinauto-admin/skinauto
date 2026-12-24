import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { getGetBotStatusQueryKey } from '../../api/generated/bot/bot';
import type { OperatorResponse } from '../../api/generated/model';
import {
  getGetOperatorsQueryKey,
  getGetOperatorsSteamQueryKey,
  putOperatorsSteam,
  useGetOperatorsSteam,
  usePutOperatorsSteamConsent
} from '../../api/generated/operators/operators';
import { getGetSettingsQueryKey } from '../../api/generated/settings/settings';
import { useAutosave } from '../../autosave';
import { formatMoney } from '../../money';
import { IconAlertTriangle, IconPlug } from '../icons';
import { Button } from '../ui/Button';
import { Field, Input } from '../ui/Field';
import { Spinner } from '../ui/Spinner';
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

// Steam's trading half, labelled "Steam Market" so a row chip cannot be read as the account section. Custody - signing
// in, holding items, confirming trades - is the /steam section and is required;
// this venue is optional, undocumented, and has no credential to add. Accepting the risk is the whole of its setup, so
// the consent gate stands where market.csgo.com's API key field does.
export function SteamOperatorCard({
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

  const detail = useGetOperatorsSteam();
  const [acknowledged, setAcknowledged] = useState(false);
  const [pollInterval, setPollInterval] = useState(operator.pollIntervalSeconds);

  // Re-seed the draft whenever a fresh row arrives (adjust-state-during-render), so a save is reflected back.
  const [syncedFrom, setSyncedFrom] = useState(operator);
  if (operator !== syncedFrom) {
    setSyncedFrom(operator);
    setPollInterval(operator.pollIntervalSeconds);
  }

  const refresh = () => Promise.all(Invalidates.map((queryKey) => queryClient.invalidateQueries({ queryKey })));

  const save = useAutosave(() => putOperatorsSteam({ pollIntervalSeconds: pollInterval }), Invalidates);
  const acceptTerms = usePutOperatorsSteamConsent({ mutation: { onSuccess: refresh } });

  const accepted = detail.data?.termsAcceptedAt ?? null;
  // The gate is not itself a problem to fix, and anything else blocking the venue has to be fixed before it: there is no
  // point accepting the risk of a market the app cannot reach yet.
  const problems = operator.problems.filter((p) => p.messageKey !== 'operators.steam.noConsent');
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
      name={t('operators.steam.name')}
      icon={<IconPlug className="h-4 w-4" />}
      pill={<OperatorStatusPill status={operator.status} />}
      aside={<VenueActivityBadge operator={operator} />}
      summary={
        problem ??
        ([balance, waiting].filter(Boolean).join(' · ') ||
          (operator.enabled ? t('operators.steam.description') : t('operators.steam.off')))
      }
      open={open}
      onToggle={onToggle}
    >
      {problems.length > 0 && <OperatorProblems problems={problems} />}

      {detail.isPending ? (
        <Spinner className="h-4 w-4" />
      ) : problems.length > 0 && accepted == null ? null : accepted == null ? (
        <OperatorSection title={t('operators.steam.terms.title')}>
          <div className="flex gap-2 rounded-control border border-warning/40 bg-warning-soft p-3 text-sm text-warning">
            <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
            <span>{t('operators.steam.terms.risk')}</span>
          </div>
          <p className="text-sm text-muted">{t('operators.steam.terms.unsanctioned')}</p>
          <p className="text-sm text-muted">{t('operators.steam.terms.agreement')}</p>
          <p className="text-sm text-muted">{t('operators.steam.terms.hold')}</p>
          <label className="flex items-start gap-2.5 text-sm text-ink">
            <input
              type="checkbox"
              checked={acknowledged}
              onChange={(event) => setAcknowledged(event.target.checked)}
              className="mt-[3px] h-3.5 w-3.5 shrink-0 accent-primary"
            />
            <span>{t('operators.steam.terms.acknowledge')}</span>
          </label>
          <div className="flex items-center gap-3">
            <Button size="sm" onClick={() => acceptTerms.mutate()} disabled={!acknowledged || acceptTerms.isPending}>
              {t('operators.steam.terms.accept')}
            </Button>
            {acceptTerms.isError && <span className="text-sm text-danger">{(acceptTerms.error as Error).message}</span>}
          </div>
        </OperatorSection>
      ) : (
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
          {/* No Save button and no pause switch: the interval writes itself, and trading here is allowed exactly when the
              user has acknowledged what it risks, so there is no second state to offer them. */}
          <AutosaveError state={save} />
        </OperatorSection>
      )}
    </OperatorCard>
  );
}
