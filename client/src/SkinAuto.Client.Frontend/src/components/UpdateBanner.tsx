import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useUpdateApply } from '../updateApply';

export function UpdateBanner({ version }: { version: string }) {
  const { t } = useTranslation();
  const [dismissed, setDismissed] = useState(false);
  const { applying, apply } = useUpdateApply();

  if (dismissed) {
    return null;
  }

  return (
    <div className="flex items-center justify-between gap-3 border-b border-primary/20 bg-primary-soft px-6 py-2 text-sm text-primary">
      <span>{t('update.available', { version })}</span>
      <div className="flex items-center gap-3">
        <button
          type="button"
          onClick={apply}
          disabled={applying}
          className="rounded bg-primary px-2.5 py-1 text-xs font-medium text-white disabled:opacity-60"
        >
          {applying ? t('update.applying') : t('update.applyNow')}
        </button>
        <button
          type="button"
          onClick={() => setDismissed(true)}
          className="text-xs font-medium underline-offset-2 hover:underline"
        >
          {t('update.dismiss')}
        </button>
      </div>
    </div>
  );
}
