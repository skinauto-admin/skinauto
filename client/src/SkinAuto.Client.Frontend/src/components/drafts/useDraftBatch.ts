import { useRef, useState } from 'react';

/** What a per-item editor hands back on save: the input to send, or null once it has shown the user what is wrong. */
export interface EditorHandle<T> {
  build: () => T | null;
}

export interface Draft {
  id: string;
}

let nextId = 0;
export const draftId = () => `draft-${++nextId}`;

// The state behind an add-several dialog. Each draft's editor owns its own form state and queries, so they load in
// parallel; this only tracks which drafts exist and how saving them went.
export function useDraftBatch<D extends Draft, I>(save: (input: I) => Promise<unknown>) {
  const [drafts, setDrafts] = useState<D[]>([]);
  const [failures, setFailures] = useState<Record<string, string>>({});
  const [saving, setSaving] = useState(false);
  const editors = useRef(new Map<string, EditorHandle<I>>());

  // Newest first, so a card appears right under the box it was pasted into.
  const add = (more: D[]) => setDrafts((current) => [...[...more].reverse(), ...current]);

  const remove = (id: string) => {
    setDrafts((current) => current.filter((d) => d.id !== id));
    setFailures((current) => Object.fromEntries(Object.entries(current).filter(([key]) => key !== id)));
  };

  const editorRef = (id: string) => (handle: EditorHandle<I> | null) => {
    if (handle) editors.current.set(id, handle);
    else editors.current.delete(id);
  };

  /** Saves every draft; the saved ones leave, the refused ones stay with the reason. Returns how many were not added. */
  const saveAll = async (): Promise<number> => {
    // Every editor is asked, not just up to the first bad one, so each card shows its own problems at once.
    const built = drafts.map((draft) => ({ draft, input: editors.current.get(draft.id)?.build() ?? null }));
    const invalid = built.filter((b) => b.input === null).length;
    if (invalid > 0) {
      return invalid;
    }

    setSaving(true);
    const failed: Record<string, string> = {};
    // One at a time: the venue rate limit and the local database are shared, and a refusal must name its own item.
    for (const { draft, input } of built) {
      try {
        await save(input!);
      } catch (e) {
        failed[draft.id] = (e as Error).message;
      }
    }
    setSaving(false);
    setFailures(failed);
    setDrafts((current) => current.filter((d) => d.id in failed));
    return Object.keys(failed).length;
  };

  return { drafts, failures, saving, add, remove, editorRef, saveAll };
}
