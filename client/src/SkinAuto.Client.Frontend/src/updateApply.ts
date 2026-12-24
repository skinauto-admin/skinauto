import { create } from 'zustand';
import { postUpdateApply } from './api/generated/update/update';

interface UpdateApplyState {
  applying: boolean;
  apply: () => void;
}

// Applying an update stops the local service mid-request, so a failed request means "restarting", not an error.
// Only an answer of false (nothing was applied) brings the app back. Shared so the layout stops polling into a
// "service unreachable" screen while the banner or the hard stop restarts the app.
export const useUpdateApply = create<UpdateApplyState>((set) => ({
  applying: false,
  apply: () => {
    set({ applying: true });
    void postUpdateApply().then(
      (applied) => {
        if (!applied) {
          set({ applying: false });
        }
      },
      () => undefined
    );
  }
}));
