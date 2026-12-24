import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import * as fileTransfer from '../../api/fileTransfer';
import type { TradingList } from '../../api/fileTransfer';
import { getGetBuyingQueryKey } from '../../api/generated/buying/buying';
import type { ProfileResponse } from '../../api/generated/model';
import { getGetProfilesQueryKey } from '../../api/generated/profiles/profiles';
import { getGetSellingQueryKey } from '../../api/generated/selling/selling';
import { saveBlob } from '../backup/backupFiles';
import { IconDownload, IconTrash, IconUpload, IconX } from '../icons';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import { cn } from '../ui/utils';

const iconButton =
  'grid h-9 w-9 place-items-center rounded-control text-muted transition-colors hover:bg-surface-muted hover:text-ink disabled:pointer-events-none disabled:opacity-50';

interface PendingImport {
  file: string;
  text: string;
  count: number | null;
}

// The whole-list buttons of a Buying or Selling panel's header: icons with a tooltip,
// so they stay quiet next to Add item at any width. Export's arrow points out of the app and Import's into it. Import replaces the list; Clear all keeps the panel's own confirm.
// Export and Clear all only appear when there is a list to act on.
export function ListActions({ list, empty, onClear }: { list: TradingList; empty: boolean; onClear: () => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [pending, setPending] = useState<PendingImport | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  const exportList = useMutation({
    mutationFn: () => {
      // The shell has already loaded the profiles; only the file name wants the viewed one's name.
      const profile =
        queryClient.getQueryData<ProfileResponse[]>(getGetProfilesQueryKey())?.find((p) => p.viewed)?.name ?? 'profile';
      return saveBlob(() => fileTransfer.exportList(list), fileName(list, profile), {
        description: t('lists.fileType'),
        mime: 'application/json',
        extension: '.json'
      });
    }
  });

  const importList = useMutation({
    mutationFn: (text: string) => fileTransfer.importList(list, text),
    onSuccess: () => {
      setPending(null);
      const queryKey = list === 'buying' ? getGetBuyingQueryKey() : getGetSellingQueryKey();
      return queryClient.invalidateQueries({ queryKey });
    }
  });

  const pickFile = async (file: File | undefined) => {
    if (!file) {
      return;
    }
    const text = await file.text();
    importList.reset();
    setPending({ file: file.name, text, count: countItems(text) });
  };

  return (
    <div className="relative flex items-center gap-1">
      {!empty && (
        <button
          type="button"
          aria-label={t('lists.export')}
          title={t('lists.exportHint')}
          disabled={exportList.isPending}
          onClick={() => exportList.mutate()}
          className={iconButton}
        >
          <IconUpload className="h-4 w-4" />
        </button>
      )}
      <button
        type="button"
        aria-label={t('lists.import')}
        title={t('lists.importHint')}
        onClick={() => fileInput.current?.click()}
        className={iconButton}
      >
        <IconDownload className="h-4 w-4" />
      </button>
      {!empty && (
        <button
          type="button"
          aria-label={t('lists.clearAll')}
          title={t('lists.clearAll')}
          onClick={onClear}
          className={cn(iconButton, 'hover:bg-danger-soft hover:text-danger')}
        >
          <IconTrash className="h-4 w-4" />
        </button>
      )}

      {exportList.isError && (
        <div
          role="alert"
          className="absolute right-0 top-full z-20 mt-1 flex w-64 items-start gap-2 rounded-control border border-danger/30 bg-danger-soft px-3 py-2 text-xs text-danger shadow-soft"
        >
          <span className="min-w-0 flex-1">{t('lists.exportFailed', { message: exportList.error.message })}</span>
          <button
            type="button"
            aria-label={t('lists.dismiss')}
            onClick={() => exportList.reset()}
            className="shrink-0 hover:opacity-70"
          >
            <IconX className="h-3.5 w-3.5" />
          </button>
        </div>
      )}

      <input
        ref={fileInput}
        type="file"
        accept=".json,application/json"
        className="hidden"
        aria-label={t('lists.importHint')}
        onChange={(event) => {
          void pickFile(event.target.files?.[0]);
          event.target.value = '';
        }}
      />

      <ConfirmDialog
        open={pending !== null}
        title={t('lists.importTitle')}
        body={
          pending?.count == null
            ? t('lists.importBodyUnknown', { file: pending?.file })
            : t('lists.importBody', { file: pending.file, count: pending.count })
        }
        confirmLabel={t('lists.importConfirm')}
        pending={importList.isPending}
        error={importList.error?.message}
        onConfirm={() => pending && importList.mutate(pending.text)}
        onClose={() => setPending(null)}
      />
    </div>
  );
}

// Only for the confirm's wording; whether the file is acceptable is the shell's call, so an unreadable one still goes up
// and comes back with the reason.
function countItems(text: string): number | null {
  try {
    const items = (JSON.parse(text) as { items?: unknown }).items;
    return Array.isArray(items) ? items.length : null;
  } catch {
    return null;
  }
}

function fileName(list: TradingList, profile: string): string {
  const slug = profile.replace(/[^A-Za-z0-9]+/g, '-').replace(/^-+|-+$/g, '') || 'profile';
  return `skinauto-${list}-${slug}-${new Date().toISOString().slice(0, 10)}.json`;
}
