import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import { capture } from '../test/http';
import { useUpdateApply } from '../updateApply';
import { UpdateBanner } from './UpdateBanner';

afterEach(() => {
  cleanup();
  useUpdateApply.setState({ applying: false });
});

describe('UpdateBanner', () => {
  it('shows the available version', () => {
    render(<UpdateBanner version="1.2.3" />);

    expect(screen.getByText(/1\.2\.3 is available/i)).toBeInTheDocument();
  });

  it('applies the update and shows the applying state', async () => {
    const applies = capture('/api/update/apply', 'post', true);
    render(<UpdateBanner version="1.2.3" />);

    await userEvent.click(screen.getByRole('button', { name: 'Update & restart' }));

    await waitFor(() => expect(applies).toHaveLength(1));
    expect(screen.getByRole('button', { name: 'Updating…' })).toBeInTheDocument();
  });

  it('dismisses the banner', async () => {
    render(<UpdateBanner version="1.2.3" />);

    await userEvent.click(screen.getByRole('button', { name: 'Dismiss' }));

    expect(screen.queryByText(/is available/i)).not.toBeInTheDocument();
  });
});
