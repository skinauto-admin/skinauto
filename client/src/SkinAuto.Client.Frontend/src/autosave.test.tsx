import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, cleanup, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useAutosave } from './autosave';
import { AutosaveError } from './components/ui/AutosaveError';

function Panel({ save }: { save: () => Promise<unknown> }) {
  const autosave = useAutosave(save);
  return (
    <>
      <button onClick={autosave.queue}>Change</button>
      <AutosaveError state={autosave} />
    </>
  );
}

function renderPanel(save: () => Promise<unknown>) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <Panel save={save} />
    </QueryClientProvider>
  );
}

beforeEach(() => vi.useFakeTimers({ shouldAdvanceTime: true }));

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

async function advance(ms: number) {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(ms);
  });
}

describe('useAutosave', () => {
  it('writes after the debounce and says nothing about it', async () => {
    const save = vi.fn(() => Promise.resolve());
    renderPanel(save);

    await act(async () => screen.getByRole('button', { name: 'Change' }).click());

    expect(save).not.toHaveBeenCalled();

    await advance(700);
    await advance(50);

    expect(save).toHaveBeenCalledTimes(1);
    expect(document.body.textContent).toBe('Change');
  });

  it('writes once for a burst of changes', async () => {
    const save = vi.fn(() => Promise.resolve());
    renderPanel(save);

    const change = screen.getByRole('button', { name: 'Change' });
    await act(async () => {
      change.click();
      change.click();
      change.click();
    });
    await advance(700);

    expect(save).toHaveBeenCalledTimes(1);
  });

  it('shows a failure, which is the only outcome worth saying anything about', async () => {
    renderPanel(() => Promise.reject(new Error('Disk full')));

    await act(async () => screen.getByRole('button', { name: 'Change' }).click());
    await advance(700);
    // The rejection settles a tick after the debounce fires.
    await advance(50);

    expect(screen.getByText('Disk full')).toBeInTheDocument();
  });
});
