import { useTranslation } from 'react-i18next';
import { IconAlertTriangle } from './icons';
import { Button } from './ui/Button';

// The local service behind the window did not answer - the one failure that leaves nothing else worth showing.
export function ServiceError({ onRetry, pending }: { onRetry: () => void; pending?: boolean }) {
  const { t } = useTranslation();

  return (
    <div className="flex h-full items-center justify-center bg-canvas p-6">
      <div className="w-full max-w-md rounded-card border border-danger/30 bg-surface p-8 text-center shadow-soft">
        <span className="mx-auto flex h-12 w-12 items-center justify-center rounded-full bg-danger-soft text-danger">
          <IconAlertTriangle className="h-6 w-6" />
        </span>
        <h1 className="mt-4 text-lg font-semibold text-ink">{t('serviceError.title')}</h1>
        <p className="mt-2 text-sm leading-relaxed text-muted">{t('serviceError.body')}</p>
        <Button className="mt-6 w-full" onClick={onRetry} disabled={pending}>
          {t('serviceError.retry')}
        </Button>
      </div>
    </div>
  );
}
