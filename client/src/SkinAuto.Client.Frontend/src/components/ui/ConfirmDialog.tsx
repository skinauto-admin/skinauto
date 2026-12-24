import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { IconAlertTriangle } from '../icons';
import { Button } from './Button';
import { useEscapeToClose } from './useEscapeToClose';

interface ConfirmDialogProps {
  open: boolean;
  title: string;
  body: ReactNode;
  confirmLabel: string;
  cancelLabel?: string;
  tone?: 'danger' | 'primary';
  pending?: boolean;
  error?: string;
  onConfirm: () => void;
  onClose: () => void;
}

export function ConfirmDialog({
  open,
  title,
  body,
  confirmLabel,
  cancelLabel,
  tone = 'danger',
  pending = false,
  error,
  onConfirm,
  onClose
}: ConfirmDialogProps) {
  const { t } = useTranslation();
  useEscapeToClose(onClose, !open || pending);

  if (!open) {
    return null;
  }

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4"
      role="dialog"
      aria-modal="true"
    >
      <div className="w-full max-w-sm overflow-hidden rounded-card border border-border bg-surface shadow-[0_24px_70px_-20px_rgba(23,35,27,0.45)]">
        <div className="flex items-start gap-3 px-6 pt-6">
          <span
            className={
              tone === 'danger'
                ? 'flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-danger-soft text-danger'
                : 'flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-primary-soft text-primary'
            }
          >
            <IconAlertTriangle className="h-4 w-4" />
          </span>
          <div className="min-w-0 space-y-1 pt-0.5">
            <h2 className="text-sm font-semibold text-ink">{title}</h2>
            <p className="text-xs leading-relaxed text-muted">{body}</p>
            {error && (
              <p role="alert" className="text-xs leading-relaxed text-danger">
                {error}
              </p>
            )}
          </div>
        </div>
        <div className="mt-6 flex items-center justify-end gap-2 border-t border-border px-6 py-4">
          <Button size="sm" variant="ghost" onClick={onClose} disabled={pending}>
            {cancelLabel ?? t('common.cancel')}
          </Button>
          <Button size="sm" variant={tone === 'danger' ? 'danger' : 'primary'} onClick={onConfirm} disabled={pending}>
            {confirmLabel}
          </Button>
        </div>
      </div>
    </div>
  );
}
