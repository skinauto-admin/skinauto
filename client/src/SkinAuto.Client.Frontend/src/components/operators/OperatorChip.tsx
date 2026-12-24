import { useTranslation } from 'react-i18next';
import type { OperatorResponseId, OperatorResponseStatus } from '../../api/generated/model';
import { operatorName, type OperatorMap } from '../../operators';

const chip = 'rounded px-1.5 py-0.5 text-[10px] font-medium uppercase tracking-wide';

export function OperatorChip({ operator, group }: { operator: OperatorResponseId | null; group: string | null }) {
  const { t } = useTranslation();

  return (
    <>
      {operator && <span className={`${chip} bg-surface-muted text-muted`}>{operatorName(operator, t)}</span>}
      {group && <span className={`${chip} bg-surface-muted text-muted`}>{group}</span>}
    </>
  );
}

// A row whose venue is paused, unconfigured or erroring keeps its place and says so: the engine skips it, and silence
// there is indistinguishable from a bug.
export function OperatorRowBadge({
  operator,
  operators
}: {
  operator: OperatorResponseId | null;
  operators: OperatorMap;
}) {
  const { t } = useTranslation();
  const status: OperatorResponseStatus | undefined = operator ? operators.get(operator)?.status : undefined;

  // Checking is a slow market's first answer still out, not something wrong with the row.
  if (status === undefined || status === 'ready' || status === 'checking') {
    return null;
  }

  return (
    <span
      className={`${chip} bg-warning-soft font-semibold text-warning`}
      title={t('operators.rowBadge.hint', { name: operatorName(operator, t) })}
    >
      {t(`operators.rowBadge.${status}`)}
    </span>
  );
}
