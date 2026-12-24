import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { DryRunToggle } from './DryRunToggle';

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe('DryRunToggle', () => {
  it('shows the test-mode caption when dry-run', () => {
    render(<DryRunToggle dryRun onToggle={() => {}} />);

    expect(screen.getByText(/Test mode/i)).toBeInTheDocument();
  });

  it('shows the live caption when off', () => {
    render(<DryRunToggle dryRun={false} onToggle={() => {}} />);

    expect(screen.getByText(/the bot trades for real/i)).toBeInTheDocument();
  });

  it('toggles to off from dry-run', async () => {
    const onToggle = vi.fn();
    render(<DryRunToggle dryRun onToggle={onToggle} />);

    await userEvent.click(screen.getByRole('radio', { name: 'Off' }));

    expect(onToggle).toHaveBeenCalled();
  });

  it('toggles to on from live', async () => {
    const onToggle = vi.fn();
    render(<DryRunToggle dryRun={false} onToggle={onToggle} />);

    await userEvent.click(screen.getByRole('radio', { name: 'On' }));

    expect(onToggle).toHaveBeenCalled();
  });
});
