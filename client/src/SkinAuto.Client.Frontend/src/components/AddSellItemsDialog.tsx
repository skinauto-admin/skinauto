import { useQueries, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { AddSellItemRequest } from '../api/generated/model';
import { getGetSellingQueryKey, postSelling } from '../api/generated/selling/selling';
import { DraftBatchDialog } from './drafts/DraftBatchDialog';
import { groupKey, itemInfoQuery, type InventoryGroup } from './drafts/itemQueries';
import { draftId, useDraftBatch, type Draft } from './drafts/useDraftBatch';
import { SellInventoryPicker } from './SellInventoryPicker';
import { SellItemEditor, type SellItemInput } from './SellItemEditor';
import { Button } from './ui/Button';

interface SellDraft extends Draft {
  group: InventoryGroup;
}

interface AddSellItemsDialogProps {
  open: boolean;
  onClose: () => void;
}

export function AddSellItemsDialog({ open, onClose }: AddSellItemsDialogProps) {
  // Unmounted while closed, so every opening starts from an empty batch.
  return open ? <AddSellItems onClose={onClose} /> : null;
}

function AddSellItems({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const batch = useDraftBatch<SellDraft, SellItemInput>((input) => postSelling(input as AddSellItemRequest));
  const [picking, setPicking] = useState(true);
  const [notAdded, setNotAdded] = useState(0);

  const infos = useQueries({
    queries: batch.drafts.map((d) =>
      itemInfoQuery({ operator: d.group.operator, hashName: d.group.marketHashName, ref: d.group.ref })
    )
  });
  const loading = infos.some((i) => i.isPending);

  const picked = new Set(batch.drafts.map((d) => groupKey(d.group)));
  const toggle = (group: InventoryGroup) => {
    const existing = batch.drafts.find((d) => groupKey(d.group) === groupKey(group));
    if (existing) batch.remove(existing.id);
    else batch.add([{ id: draftId(), group }]);
  };

  // Removing the last card leaves nothing to review, so it goes back to the picker rather than an empty page.
  const remove = (id: string) => {
    batch.remove(id);
    if (batch.drafts.length === 1) setPicking(true);
  };

  const add = async () => {
    const left = await batch.saveAll();
    setNotAdded(left);
    await queryClient.invalidateQueries({ queryKey: getGetSellingQueryKey() });
    if (left === 0) onClose();
  };

  const count = batch.drafts.length;

  return (
    <DraftBatchDialog
      title={t('selling.dialog.addTitle')}
      messages={notAdded > 0 ? [t('drafts.notAdded', { count: notAdded })] : []}
      saving={batch.saving}
      footerStart={
        !picking && (
          <Button variant="ghost" size="sm" onClick={() => setPicking(true)} disabled={batch.saving}>
            {t('drafts.back')}
          </Button>
        )
      }
      action={picking ? t('drafts.next', { count }) : t('drafts.add', { count })}
      actionDisabled={count === 0 || (!picking && loading)}
      onAction={() => (picking ? setPicking(false) : void add())}
      onClose={onClose}
    >
      {/* Both stay mounted, so going back for more keeps the picker's filters and every card's edits. */}
      <div hidden={!picking}>
        <SellInventoryPicker picked={picked} onToggle={toggle} />
      </div>
      <div hidden={picking} className="space-y-3">
        {batch.drafts.map((draft) => (
          <SellItemEditor
            key={draft.id}
            ref={batch.editorRef(draft.id)}
            variant="card"
            group={draft.group}
            error={batch.failures[draft.id]}
            onRemove={() => remove(draft.id)}
          />
        ))}
      </div>
    </DraftBatchDialog>
  );
}
