import { describe, expect, it } from 'vitest';
import { useAppStore } from './store';

describe('useAppStore', () => {
  it('toggles the busy flag', () => {
    useAppStore.getState().setBusy(true);
    expect(useAppStore.getState().busy).toBe(true);

    useAppStore.getState().setBusy(false);
    expect(useAppStore.getState().busy).toBe(false);
  });
});
