import { useTranslation } from 'react-i18next';
import { IconAlertTriangle } from '../icons';
import { Button } from './Button';

interface LoadErrorProps {
  error: Error | null;
  onRetry: () => void;
}

// Shown in place of a list that never loaded. Without it a failed read fell through to the empty state, which tells the
// user they have no items configured - the one wrong thing to say about a watch list that is merely unreachable.
export function LoadError({ error, onRetry }: LoadErrorProps) {
  const { t } = useTranslation();
  return (
    <div role="alert" className="flex flex-col items-center justify-center gap-3 px-6 py-12 text-center">
      <span className="flex h-12 w-12 items-center justify-center rounded-full bg-danger-soft text-danger">
        <IconAlertTriangle className="h-5 w-5" />
      </span>
      <div className="space-y-1">
        <p className="text-sm font-semibold text-ink">{t('common.loadFailed')}</p>
        {error?.message && <p className="mx-auto max-w-sm text-sm leading-relaxed text-muted">{error.message}</p>}
      </div>
      <Button size="sm" variant="secondary" onClick={onRetry}>
        {t('common.retry')}
      </Button>
    </div>
  );
}
