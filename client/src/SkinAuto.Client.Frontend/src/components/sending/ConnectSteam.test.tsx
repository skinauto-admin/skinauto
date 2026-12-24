import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { getGetSteamStatusQueryKey } from '../../api/generated/steam/steam';
import { capture, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { ConnectSteam } from './ConnectSteam';

afterEach(cleanup);

const qr = { challengeUrl: 'steam://x' };

describe('ConnectSteam', () => {
  it('does not generate a QR until the user asks for one', async () => {
    const beginQr = capture('/api/steam/login/qr', 'post', qr);
    respond('/api/steam/login/poll', { completed: false, newChallengeUrl: null, expired: false, refused: null });
    renderWithClient(<ConnectSteam />);

    const generate = await screen.findByRole('button', { name: 'Generate QR code' });
    expect(beginQr).toHaveLength(0);

    await userEvent.click(generate);

    expect(await screen.findByText('Waiting for approval in your Steam app…')).toBeInTheDocument();
    expect(beginQr).toHaveLength(1);
  });

  it('surfaces an expired notice and regenerates only on demand', async () => {
    const beginQr = capture('/api/steam/login/qr', 'post', qr);
    respond('/api/steam/login/poll', { completed: false, newChallengeUrl: null, expired: true, refused: null });
    renderWithClient(<ConnectSteam />);

    await userEvent.click(await screen.findByRole('button', { name: 'Generate QR code' }));

    expect(await screen.findByText('QR code expired — generate a new one to try again.')).toBeInTheDocument();
    expect(beginQr).toHaveLength(1);

    await userEvent.click(screen.getByRole('button', { name: 'Refresh QR code' }));
    await waitFor(() => expect(beginQr).toHaveLength(2));
  });

  // The one refusal the app raises on its own rather than relaying from Steam: another profile already holds this
  // account, and two profiles trading one inventory would bid against each other.
  it('reports a Steam account another profile already holds', async () => {
    respond('/api/steam/login/qr', qr, 'post');
    respond('/api/steam/login/poll', {
      completed: false,
      newChallengeUrl: null,
      expired: false,
      refused: 'This Steam account is already signed in on the "Second" profile.'
    });
    renderWithClient(<ConnectSteam />);

    await userEvent.click(await screen.findByRole('button', { name: 'Generate QR code' }));

    expect(await screen.findByText(/already signed in on the "Second" profile/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Refresh QR code' })).toBeInTheDocument();
  });

  it('refreshes the steam status once the login completes', async () => {
    respond('/api/steam/login/qr', qr, 'post');
    respond('/api/steam/login/poll', { completed: true, newChallengeUrl: null, expired: false, refused: null });
    const { queryClient } = renderWithClient(<ConnectSteam />);
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');

    await userEvent.click(await screen.findByRole('button', { name: 'Generate QR code' }));

    await waitFor(() => expect(invalidate).toHaveBeenCalledWith({ queryKey: getGetSteamStatusQueryKey() }));
  });

  it('logs in with credentials and a guard code', async () => {
    respond('/api/steam/login/credentials', { guards: [2] }, 'post');
    const submitGuard = capture('/api/steam/login/guard-code', 'post');
    respond('/api/steam/login/poll', { completed: false, newChallengeUrl: null, expired: false, refused: null });
    renderWithClient(<ConnectSteam />);

    await userEvent.click(await screen.findByRole('tab', { name: 'Password' }));
    await userEvent.type(screen.getByLabelText('Account name'), 'alice');
    await userEvent.type(screen.getByLabelText('Password'), 'secret');
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    await userEvent.type(await screen.findByLabelText('Steam Guard code'), '12345');
    await userEvent.click(screen.getByRole('button', { name: 'Verify' }));

    await waitFor(() => expect(submitGuard).toEqual([{ channel: 2, code: '12345' }]));
  });
});
