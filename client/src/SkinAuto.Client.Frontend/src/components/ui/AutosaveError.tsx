import type { Autosave } from '../../autosave';

// Speaks only when a write failed. Success and progress are both silent: the control the user moved already shows
// the new state, and status text on every write is what makes the one message that matters easy to miss.
export function AutosaveError({ state }: { state: Autosave }) {
  return state.error ? <span className="text-sm text-danger">{state.error.message}</span> : null;
}
