import { useMutation, useQueryClient, type QueryKey } from '@tanstack/react-query';
import { useCallback, useEffect, useRef } from 'react';

export interface Autosave {
  queue: () => void;
  error: Error | null;
}

// One debounced write behind a panel's controls, so settings need no Save button. A setting the user has just changed is
// one they have decided on; asking them to confirm it again is the app not trusting its own inputs, and it leaves a
// half-finished edit looking applied when it is not.
//
// Queued explicitly from the change handler rather than watched for: these forms re-seed themselves from the server, and
// a hook that fired on any value change would write that snapshot straight back.
export function useAutosave(save: () => Promise<unknown>, invalidate: readonly QueryKey[] = [], delay = 700): Autosave {
  const queryClient = useQueryClient();

  // The closure reads live state, so it is kept in a ref rather than made a dependency of anything.
  const latest = useRef(save);
  useEffect(() => {
    latest.current = save;
  });

  // Nothing is said on success: the control the user just moved is the acknowledgement, and a tick that appears
  // on every write is noise the eye learns to skip - which is precisely when the error would be missed.
  const mutation = useMutation({
    mutationFn: () => latest.current(),
    onSuccess: () => Promise.all(invalidate.map((queryKey) => queryClient.invalidateQueries({ queryKey })))
  });

  const mutate = useRef(mutation.mutate);
  useEffect(() => {
    mutate.current = mutation.mutate;
  });

  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const queue = useCallback(() => {
    clearTimeout(timer.current);
    timer.current = setTimeout(() => mutate.current(), delay);
  }, [delay]);

  useEffect(() => () => clearTimeout(timer.current), []);

  return { queue, error: mutation.error as Error | null };
}
