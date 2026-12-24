import { useQueries, useQueryClient } from '@tanstack/react-query';
import { useState, type ClipboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { getGetBuyingQueryKey, postBuying, useGetBuying } from '../api/generated/buying/buying';
import type { AddBuyItemRequest, ResolvedItemResponse } from '../api/generated/model';
import { operatorName, useOperators } from '../operators';
import { BuyItemEditor, type BuyItemInput } from './BuyItemEditor';
import { DraftBatchDialog } from './drafts/DraftBatchDialog';
import { itemInfoQuery, resolveQuery } from './drafts/itemQueries';
import { draftId, useDraftBatch, type Draft } from './drafts/useDraftBatch';
import { IconAlertTriangle } from './icons';
import { Field, Input } from './ui/Field';
import { cn } from './ui/utils';

interface BuyDraft extends Draft {
  link: string;
}

interface Rejected {
  link: string;
  reason: string;
}

interface AddBuyItemsDialogProps {
  open: boolean;
  onClose: () => void;
}

export function AddBuyItemsDialog({ open, onClose }: AddBuyItemsDialogProps) {
  // Unmounted while closed, so every opening starts from an empty batch.
  return open ? <AddBuyItems onClose={onClose} /> : null;
}

const infoKeyOf = (item: ResolvedItemResponse) => `${item.operator}|${item.operatorRef ?? ''}|${item.marketHashName}`;

const itemKey = (operator: string, ref: string | null, hashName: string, phase: string | null) =>
  `${operator}|${ref ?? ''}|${hashName}|${phase ?? ''}`;

// Split on whitespace: links never contain any, and a column of links copied from a spreadsheet or a chat is the case
// this dialog exists for.
const linksIn = (text: string) => text.split(/\s+/).filter((part) => part.length > 0);

function AddBuyItems({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const operators = useOperators();
  const queryClient = useQueryClient();
  const batch = useDraftBatch<BuyDraft, BuyItemInput>((input) => postBuying(input as AddBuyItemRequest));
  const [link, setLink] = useState('');
  const [rejected, setRejected] = useState<Rejected[]>([]);
  const [notAdded, setNotAdded] = useState(0);

  const existing = useGetBuying({ query: { staleTime: 30_000 } });
  // One query per distinct link and item, not per draft: a link pasted twice is one request, and the same key twice in
  // one useQueries is something the library warns about.
  const links = [...new Set(batch.drafts.map((d) => d.link))];
  const resolves = useQueries({ queries: links.map(resolveQuery) });
  const resolvedBy = new Map(links.map((l, i) => [l, resolves[i]]));
  const found = [...new Map(resolves.flatMap((r) => (r.data ? [[infoKeyOf(r.data), r.data] as const] : []))).values()];
  const infos = useQueries({
    queries: found.map((item) =>
      itemInfoQuery({ operator: item.operator, hashName: item.marketHashName, ref: item.operatorRef })
    )
  });
  const infoBy = new Map(found.map((item, i) => [infoKeyOf(item), infos[i]]));
  const venueNames = [...operators.values()].map((o) => operatorName(o.id, t)).join(', ');

  // A link that is not an item - the store's front page, another site - never becomes a card. It goes back into the box
  // with the reason, unless the user has already started on the next link there.
  const reject = (draft: BuyDraft, reason: string) => {
    batch.remove(draft.id);
    setRejected((current) => [...current, { link: draft.link, reason }]);
    setLink((current) => (current === '' ? draft.link : current));
  };

  const addLinks = (text: string) => {
    const drafts = linksIn(text).map((l) => ({ id: draftId(), link: l }));
    if (drafts.length === 0) return;
    batch.add(drafts);
    setLink('');
    setRejected([]);
    setNotAdded(0);
    for (const draft of drafts) {
      // The same query the card reads, so this costs no second request; it is here only to hear the verdict.
      queryClient.fetchQuery(resolveQuery(draft.link)).then(
        (item) => {
          if (!item) reject(draft, t('operators.unknownLink', { venues: venueNames }));
        },
        (e: Error) => reject(draft, e.message)
      );
    }
  };

  const onPaste = (event: ClipboardEvent<HTMLInputElement>) => {
    const text = event.clipboardData.getData('text');
    if (linksIn(text).length === 0) return;
    // Taken straight to a card rather than left in the box: the next link is the next thing the user pastes.
    event.preventDefault();
    addLinks(`${link} ${text}`);
  };

  const listed = new Set((existing.data ?? []).map((i) => itemKey(i.operator, i.ref, i.marketHashName, i.phase)));
  const seen = new Set<string>();
  // Drafts are newest first, so walk oldest first: the second paste of a link is the one called a repeat.
  const warnings = new Map<string, string>();
  for (const draft of [...batch.drafts].reverse()) {
    const item = resolvedBy.get(draft.link)?.data;
    if (!item) continue;
    const key = itemKey(item.operator, item.operatorRef, item.marketHashName, item.variant);
    if (listed.has(key)) warnings.set(draft.id, t('drafts.alreadyListed'));
    else if (seen.has(key)) warnings.set(draft.id, t('drafts.duplicate'));
    seen.add(key);
  }

  const loading = batch.drafts.some((draft) => {
    const resolved = resolvedBy.get(draft.link);
    if (!resolved || resolved.isPending) return true;
    return resolved.data ? infoBy.get(infoKeyOf(resolved.data))?.isPending !== false : false;
  });

  const add = async () => {
    const left = await batch.saveAll();
    setNotAdded(left);
    await queryClient.invalidateQueries({ queryKey: getGetBuyingQueryKey() });
    if (left === 0) onClose();
  };

  return (
    <DraftBatchDialog
      title={t('buying.dialog.addTitle')}
      top={
        <Field label={t('buying.dialog.link')} hint={t('buying.dialog.linkHint')}>
          {(id) => (
            <div className="space-y-1.5">
              <Input
                id={id}
                value={link}
                onChange={(e) => setLink(e.target.value)}
                onPaste={onPaste}
                onEnter={() => addLinks(link)}
                placeholder={t('buying.dialog.linkPlaceholder')}
                aria-invalid={rejected.length > 0}
                className={cn(
                  rejected.length > 0 && 'border-danger focus-visible:border-danger focus-visible:ring-danger/30'
                )}
                autoFocus
              />
              {rejected.map((r, index) => (
                <p key={index} className="flex gap-1.5 text-xs text-danger">
                  <IconAlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
                  <span className="min-w-0">
                    {rejected.length > 1 && <span className="break-all font-mono">{r.link} — </span>}
                    {r.reason}
                  </span>
                </p>
              ))}
            </div>
          )}
        </Field>
      }
      messages={notAdded > 0 ? [t('drafts.notAdded', { count: notAdded })] : []}
      saving={batch.saving}
      action={t('drafts.add', { count: batch.drafts.length })}
      actionDisabled={loading || batch.drafts.length === 0}
      onAction={() => void add()}
      onClose={onClose}
    >
      {batch.drafts.length === 0 ? (
        <p className="py-8 text-center text-sm text-muted">{t('drafts.buyEmpty')}</p>
      ) : (
        <div className="space-y-3">
          {batch.drafts.map((draft) => (
            <BuyItemEditor
              key={draft.id}
              ref={batch.editorRef(draft.id)}
              variant="card"
              link={draft.link}
              error={batch.failures[draft.id]}
              warning={warnings.get(draft.id)}
              onRemove={() => batch.remove(draft.id)}
            />
          ))}
        </div>
      )}
    </DraftBatchDialog>
  );
}
