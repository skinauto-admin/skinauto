import { useTranslation } from 'react-i18next';
import { cn } from './ui/utils';

interface DryRunToggleProps {
  dryRun: boolean;
  pending?: boolean;
  onToggle: () => void;
}

export function DryRunToggle({ dryRun, pending, onToggle }: DryRunToggleProps) {
  const { t } = useTranslation();

  return (
    <div className="flex items-center justify-between gap-4">
      <div className="min-w-0">
        <p className={cn('text-sm font-medium', dryRun ? 'text-warning' : 'text-danger')}>
          {dryRun ? t('dryRun.on') : t('dryRun.off')}
        </p>
        <p className="mt-0.5 text-xs text-muted">{dryRun ? t('dryRun.onCaption') : t('dryRun.offCaption')}</p>
      </div>

      <div
        role="radiogroup"
        aria-label={t('settings.dryRun.title')}
        className="inline-flex shrink-0 rounded-control border border-border bg-surface-muted p-1"
      >
        <button
          type="button"
          role="radio"
          aria-checked={dryRun}
          onClick={() => !dryRun && onToggle()}
          disabled={pending || dryRun}
          className={cn(
            'rounded-[7px] px-3 py-1.5 text-sm font-medium transition-colors outline-none focus-visible:ring-2 focus-visible:ring-ring/50 disabled:pointer-events-none',
            dryRun ? 'bg-warning-soft text-warning shadow-soft' : 'text-muted hover:text-ink'
          )}
        >
          {t('dryRun.on')}
        </button>
        <button
          type="button"
          role="radio"
          aria-checked={!dryRun}
          onClick={() => dryRun && onToggle()}
          disabled={pending || !dryRun}
          className={cn(
            'rounded-[7px] px-3 py-1.5 text-sm font-medium transition-colors outline-none focus-visible:ring-2 focus-visible:ring-ring/50 disabled:pointer-events-none',
            !dryRun ? 'bg-danger-soft text-danger shadow-soft' : 'text-muted hover:text-ink'
          )}
        >
          {t('dryRun.off')}
        </button>
      </div>
    </div>
  );
}
