import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { IconAlertTriangle } from '../icons';
import { Button } from '../ui/Button';
import { useEscapeToClose } from '../ui/useEscapeToClose';

interface DraftBatchDialogProps {
  title: string;
  top?: ReactNode;
  children: ReactNode;
  messages: string[];
  saving: boolean;
  footerStart?: ReactNode;
  action: string;
  actionDisabled: boolean;
  onAction: () => void;
  onClose: () => void;
}

// The frame around an add-several dialog: the single-item dialog's width, a fixed top for the input, one scrolling
// column of item cards, and the footer.
export function DraftBatchDialog({
  title,
  top,
  children,
  messages,
  saving,
  footerStart,
  action,
  actionDisabled,
  onAction,
  onClose
}: DraftBatchDialogProps) {
  const { t } = useTranslation();
  useEscapeToClose(onClose, saving);
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4">
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="draft-batch-dialog-title"
        className="flex max-h-[90vh] w-full max-w-xl flex-col overflow-hidden rounded-card border border-border bg-surface shadow-card"
      >
        <div className="shrink-0 space-y-3 border-b border-border px-6 py-4">
          <h2 id="draft-batch-dialog-title" className="text-base font-semibold text-ink">
            {title}
          </h2>
          {top}
        </div>
        <div className="min-h-0 flex-1 overflow-y-auto px-6 py-4">{children}</div>
        <div className="shrink-0 border-t border-border px-6 py-4">
          {messages.length > 0 && (
            <div
              role="alert"
              className="mb-3 flex gap-2.5 rounded-md border border-danger/30 bg-danger-soft px-3 py-2.5 text-sm text-danger"
            >
              <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
              <ul className="min-w-0 space-y-0.5">
                {messages.map((msg, index) => (
                  <li key={index}>{msg}</li>
                ))}
              </ul>
            </div>
          )}
          <div className="flex items-center justify-end gap-3">
            {footerStart && <div className="mr-auto">{footerStart}</div>}
            <Button variant="ghost" size="sm" onClick={onClose} disabled={saving}>
              {t('common.cancel')}
            </Button>
            <Button size="sm" onClick={onAction} disabled={saving || actionDisabled}>
              {action}
            </Button>
          </div>
        </div>
      </div>
    </div>
  );
}
