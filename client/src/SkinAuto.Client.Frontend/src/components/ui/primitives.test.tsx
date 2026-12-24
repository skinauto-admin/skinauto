import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { Spinner } from './Spinner';
import { StatCard } from './StatCard';
import { StatusPill } from './StatusPill';
import { Switch } from './Switch';

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe('Switch', () => {
  it('reflects checked and fires onChange', async () => {
    const onChange = vi.fn();
    render(<Switch checked onChange={onChange} ariaLabel="toggle" label="On" />);

    const control = screen.getByRole('switch', { name: 'toggle' });
    expect(control.getAttribute('aria-checked')).toBe('true');

    await userEvent.click(control);
    expect(onChange).toHaveBeenCalled();
  });

  it('renders unchecked without a label', () => {
    render(<Switch checked={false} onChange={() => {}} ariaLabel="t" />);

    expect(screen.getByRole('switch').getAttribute('aria-checked')).toBe('false');
  });
});

describe('StatusPill', () => {
  it('renders every tone including the default', () => {
    render(<StatusPill>plain</StatusPill>);
    expect(screen.getByText('plain')).toBeInTheDocument();

    for (const tone of ['neutral', 'positive', 'warning', 'danger'] as const) {
      cleanup();
      render(<StatusPill tone={tone}>{`pill ${tone}`}</StatusPill>);
      expect(screen.getByText(`pill ${tone}`)).toBeInTheDocument();
    }
  });
});

describe('StatCard', () => {
  it('shows label, value and hint', () => {
    render(<StatCard icon={<span />} label="Balance" value="$10" hint="a hint" />);

    expect(screen.getByText('Balance')).toBeInTheDocument();
    expect(screen.getByText('$10')).toBeInTheDocument();
    expect(screen.getByText('a hint')).toBeInTheDocument();
  });
});

describe('Spinner', () => {
  it('exposes a status role', () => {
    render(<Spinner light />);

    expect(screen.getByRole('status')).toBeInTheDocument();
  });
});
