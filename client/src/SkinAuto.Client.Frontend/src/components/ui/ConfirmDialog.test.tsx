import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ConfirmDialog } from './ConfirmDialog';

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe('ConfirmDialog', () => {
  it('renders nothing when closed', () => {
    render(<ConfirmDialog open={false} title="T" body="B" confirmLabel="Go" onConfirm={() => {}} onClose={() => {}} />);

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('fires confirm and close, and uses a custom cancel label', async () => {
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    render(
      <ConfirmDialog
        open
        title="Delete it?"
        body="This is permanent."
        confirmLabel="Delete"
        cancelLabel="Keep"
        tone="primary"
        onConfirm={onConfirm}
        onClose={onClose}
      />
    );

    expect(screen.getByText('Delete it?')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Delete' }));
    await userEvent.click(screen.getByRole('button', { name: 'Keep' }));

    expect(onConfirm).toHaveBeenCalled();
    expect(onClose).toHaveBeenCalled();
  });

  it('disables actions while pending', () => {
    render(<ConfirmDialog open title="T" body="B" confirmLabel="Go" pending onConfirm={() => {}} onClose={() => {}} />);

    expect((screen.getByRole('button', { name: 'Go' }) as HTMLButtonElement).disabled).toBe(true);
  });

  // A click that starts in the card and ends on the backdrop used to count as an outside click and dismiss the dialog.
  it('ignores clicks on the backdrop', async () => {
    const onClose = vi.fn();
    render(<ConfirmDialog open title="T" body="B" confirmLabel="Go" onConfirm={() => {}} onClose={onClose} />);

    await userEvent.click(screen.getByRole('dialog'));

    expect(onClose).not.toHaveBeenCalled();
  });

  it('closes on Esc', async () => {
    const onClose = vi.fn();
    render(<ConfirmDialog open title="T" body="B" confirmLabel="Go" onConfirm={() => {}} onClose={onClose} />);

    await userEvent.keyboard('{Escape}');

    expect(onClose).toHaveBeenCalledTimes(1);
  });

  // Cancel is greyed out mid-save, so Esc must not be a way around it.
  it('ignores Esc while pending', async () => {
    const onClose = vi.fn();
    render(<ConfirmDialog open pending title="T" body="B" confirmLabel="Go" onConfirm={() => {}} onClose={onClose} />);

    await userEvent.keyboard('{Escape}');

    expect(onClose).not.toHaveBeenCalled();
  });

  it('ignores Esc while closed', async () => {
    const onClose = vi.fn();
    render(<ConfirmDialog open={false} title="T" body="B" confirmLabel="Go" onConfirm={() => {}} onClose={onClose} />);

    await userEvent.keyboard('{Escape}');

    expect(onClose).not.toHaveBeenCalled();
  });
});
