import { Link } from '@tanstack/react-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { IconAlertTriangle, IconArchive } from '../icons';
import { Button } from '../ui/Button';
import { Field, Input } from '../ui/Field';
import { useEscapeToClose } from '../ui/useEscapeToClose';

interface DeleteProfileDialogProps {
  open: boolean;
  name: string;
  pending?: boolean;
  error?: string;
  onConfirm: () => void;
  onClose: () => void;
}

// Typing the name, because of what goes with the profile: its authenticator's revocation code, which is the only way back
// into that Steam account. A one-click confirm is the wrong weight for a decision nobody can undo.
export function DeleteProfileDialog({ open, name, ...rest }: DeleteProfileDialogProps) {
  // Mounted only while open, and keyed by the profile, so what the user typed cannot carry over to a different profile.
  return open ? <Confirm key={name} name={name} {...rest} /> : null;
}

function Confirm({ name, pending, error, onConfirm, onClose }: Omit<DeleteProfileDialogProps, 'open'>) {
  useEscapeToClose(onClose, pending);
  const { t } = useTranslation();
  const [typed, setTyped] = useState('');

  const matches = typed.trim() === name;

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4"
      role="dialog"
      aria-modal="true"
      aria-label={t('profiles.deleteTitle', { name })}
    >
      <div className="w-full max-w-md overflow-hidden rounded-card border border-border bg-surface shadow-[0_24px_70px_-20px_rgba(23,35,27,0.45)]">
        <div className="flex items-start gap-3 px-6 pt-6">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-danger-soft text-danger">
            <IconAlertTriangle className="h-4 w-4" />
          </span>
          <div className="min-w-0 space-y-1 pt-0.5">
            <h2 className="text-sm font-semibold text-ink">{t('profiles.deleteTitle', { name })}</h2>
            <p className="text-xs leading-relaxed text-muted">{t('profiles.deleteBody')}</p>
          </div>
        </div>

        <div className="space-y-3 px-6 pt-4">
          <Link
            to="/settings"
            onClick={onClose}
            className="inline-flex items-center gap-2 rounded-control border border-border bg-surface px-3 py-2 text-xs font-medium text-ink-soft transition-colors hover:bg-surface-muted"
          >
            <IconArchive className="h-4 w-4 text-muted" />
            {t('profiles.deleteBackup')}
          </Link>
          <Field label={t('profiles.deleteConfirmPrompt', { name })}>
            {(id) => (
              <Input
                id={id}
                autoFocus
                value={typed}
                onChange={(event) => setTyped(event.target.value)}
                onEnter={() => matches && !pending && onConfirm()}
              />
            )}
          </Field>
        </div>

        <div className="mt-5 border-t border-border px-6 py-4">
          {error && (
            <div
              role="alert"
              className="mb-3 flex gap-2.5 rounded-md border border-danger/30 bg-danger-soft px-3 py-2.5 text-sm text-danger"
            >
              <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
              <span className="min-w-0">{error}</span>
            </div>
          )}
          <div className="flex justify-end gap-2">
            <Button variant="ghost" size="sm" onClick={onClose} disabled={pending}>
              {t('common.cancel')}
            </Button>
            <Button variant="danger" size="sm" onClick={onConfirm} disabled={pending || !matches}>
              {pending ? t('profiles.deleting') : t('profiles.deleteConfirm')}
            </Button>
          </div>
        </div>
      </div>
    </div>
  );
}
