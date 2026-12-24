import { useTranslation } from 'react-i18next';

export function RiskConsent({ checked, onChange }: { checked: boolean; onChange: (checked: boolean) => void }) {
  const { t } = useTranslation();
  return (
    <>
      <p className="text-sm text-muted">{t('sending.wizard.consent.tos')}</p>
      <label className="flex items-center gap-2 text-sm text-ink">
        <input type="checkbox" checked={checked} onChange={(e) => onChange(e.target.checked)} />
        {t('sending.wizard.consent.acknowledge')}
      </label>
    </>
  );
}
