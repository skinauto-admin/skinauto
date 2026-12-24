import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import type { BuyItemResponse, MarketQuoteResponse, UpdateBuyItemRequest } from '../api/generated/model';
import { BuyItemEditor, type BuyItemInput } from './BuyItemEditor';
import type { EditorHandle } from './drafts/useDraftBatch';
import { Button } from './ui/Button';
import { useEscapeToClose } from './ui/useEscapeToClose';

interface BuyItemDialogProps {
  open: boolean;
  initial?: BuyItemResponse;
  quote?: MarketQuoteResponse | null;
  pending?: boolean;
  error?: string;
  onClose: () => void;
  onEdit: (input: UpdateBuyItemRequest) => void;
}

// Editing one existing item. Adding goes through AddBuyItemsDialog, which takes several links at once.
export function BuyItemDialog({ open, initial, quote, pending, error, onClose, onEdit }: BuyItemDialogProps) {
  const { t } = useTranslation();
  const editor = useRef<EditorHandle<BuyItemInput>>(null);
  useEscapeToClose(onClose, !open || pending);

  if (!open || !initial) {
    return null;
  }

  const submit = () => {
    const input = editor.current?.build();
    if (input) onEdit(input as UpdateBuyItemRequest);
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4">
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="buy-item-dialog-title"
        className="flex max-h-[90vh] w-full max-w-xl flex-col overflow-hidden rounded-card border border-border bg-surface shadow-card"
        onKeyDown={(event) => {
          if (event.key === 'Enter' && !event.nativeEvent.isComposing && !pending) {
            event.preventDefault();
            submit();
          }
        }}
      >
        <div className="shrink-0 border-b border-border px-6 py-4">
          <h2 id="buy-item-dialog-title" className="text-base font-semibold text-ink">
            {t('buying.dialog.editTitle')}
          </h2>
        </div>
        <div className="min-h-0 flex-1 overflow-y-auto px-6 py-5">
          {/* Keyed so reopening on another item starts from that item, not from what was typed into the last one. */}
          <BuyItemEditor key={initial.id} ref={editor} initial={initial} quote={quote} error={error} />
        </div>
        <div className="flex shrink-0 justify-end gap-3 border-t border-border px-6 py-4">
          <Button variant="ghost" size="sm" onClick={onClose} disabled={pending}>
            {t('buying.dialog.cancel')}
          </Button>
          <Button size="sm" onClick={submit} disabled={pending}>
            {t('buying.dialog.save')}
          </Button>
        </div>
      </div>
    </div>
  );
}
