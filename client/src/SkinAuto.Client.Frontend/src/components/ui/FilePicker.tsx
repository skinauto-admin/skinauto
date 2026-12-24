import { IconDownload } from '../icons';
import { cn } from './utils';

interface FilePickerProps {
  id: string;
  file: File | null;
  accept?: string;
  chooseLabel: string;
  emptyLabel: string;
  onChange: (file: File | null) => void;
}

export function FilePicker({ id, file, accept, chooseLabel, emptyLabel, onChange }: FilePickerProps) {
  return (
    <div className="flex items-center gap-3">
      <label
        htmlFor={id}
        className="inline-flex h-9 shrink-0 cursor-pointer items-center gap-2 rounded-control border border-border-strong bg-surface px-3 text-sm font-medium text-ink-soft transition-colors hover:bg-surface-muted"
      >
        <IconDownload className="h-3.5 w-3.5 text-muted" />
        {chooseLabel}
      </label>
      <span className={cn('truncate text-sm', file ? 'text-ink' : 'text-muted')}>{file?.name ?? emptyLabel}</span>
      <input
        id={id}
        type="file"
        accept={accept}
        className="hidden"
        onChange={(event) => onChange(event.target.files?.[0] ?? null)}
      />
    </div>
  );
}
