import { create } from 'zustand';

interface AppUiState {
  busy: boolean;
  setBusy: (busy: boolean) => void;
}

export const useAppStore = create<AppUiState>((set) => ({
  busy: false,
  setBusy: (busy) => set({ busy })
}));
