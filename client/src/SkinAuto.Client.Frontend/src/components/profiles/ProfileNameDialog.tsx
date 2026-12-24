import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { IconAlertTriangle } from '../icons';
import { Button } from '../ui/Button';
import { Field, Input } from '../ui/Field';
import { useEscapeToClose } from '../ui/useEscapeToClose';

interface ProfileNameDialogProps {
  open: boolean;
  title: string;
  body?: string;
  confirmLabel: string;
  initialName?: string;
  pending?: boolean;
  error?: string;
  onSubmit: (name: string) => void;
  onClose: () => void;
}

// Add and rename are the same dialog: one name, the same 1-40 rule, and the same collision message coming back from the
// server. Splitting them would be two places to keep that in step.
export function ProfileNameDialog({ open, initialName = '', ...rest }: ProfileNameDialogProps) {
  // Gate by mounting rather than by an early return, so the typed name is reset by the field being new each time the
  // dialog opens instead of by an effect that writes state during a render.
  return open ? <Form key={initialName} initialName={initialName} {...rest} /> : null;
}

function Form({
  title,
  body,
  confirmLabel,
  initialName = '',
  pending,
  error,
  onSubmit,
  onClose
}: Omit<ProfileNameDialogProps, 'open'>) {
  useEscapeToClose(onClose, pending);
  const { t } = useTranslation();
  const [name, setName] = useState(initialName);

  const trimmed = name.trim();
  const submit = () => {
    if (trimmed.length > 0 && !pending) {
      onSubmit(trimmed);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4"
      role="dialog"
      aria-modal="true"
      aria-label={title}
    >
      <div className="w-full max-w-sm overflow-hidden rounded-card border border-border bg-surface shadow-[0_24px_70px_-20px_rgba(23,35,27,0.45)]">
        <div className="space-y-3 px-6 pt-6">
          <h2 className="text-sm font-semibold text-ink">{title}</h2>
          {body && <p className="text-xs leading-relaxed text-muted">{body}</p>}
          <Field label={t('profiles.nameLabel')}>
            {(id) => (
              <Input
                id={id}
                autoFocus
                maxLength={40}
                value={name}
                placeholder={t('profiles.namePlaceholder')}
                onChange={(event) => setName(event.target.value)}
                onEnter={submit}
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
            <Button size="sm" onClick={submit} disabled={pending || trimmed.length === 0}>
              {confirmLabel}
            </Button>
          </div>
        </div>
      </div>
    </div>
  );
}
