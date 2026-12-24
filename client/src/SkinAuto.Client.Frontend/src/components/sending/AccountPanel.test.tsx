import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import { steamStatus } from '../../test/fixtures';
import { capture, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { AccountPanel } from './AccountPanel';

afterEach(cleanup);

const status = steamStatus({ steamId: '76561197960287930', profileName: null });

describe('AccountPanel', () => {
  it('shows the linked account and reveals the login code on request', async () => {
    respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
    renderWithClient(<AccountPanel status={status} />);

    expect(screen.getByText('76561197960287930')).toBeInTheDocument();
    expect(screen.queryByText('ABCDE')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Reveal code' }));

    expect(await screen.findByText('ABCDE')).toBeInTheDocument();
  });

  it('shows the profile name above the steam id', () => {
    respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
    renderWithClient(<AccountPanel status={{ ...status, profileName: 'robot123' }} />);

    expect(screen.getByText('robot123')).toBeInTheDocument();
    expect(screen.getByText('76561197960287930')).toBeInTheDocument();
  });

  it('unlinks after confirming in the dialog', async () => {
    respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
    const unlink = capture(
      '/api/steam/unlink',
      'post',
      steamStatus({ connected: false, linked: false, steamId: null, profileName: null, backupsAcknowledged: false })
    );
    renderWithClient(<AccountPanel status={status} />);

    await userEvent.click(screen.getByRole('button', { name: 'Unlink' }));
    expect(await screen.findByText('Unlink authenticator?')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, unlink' }));

    await waitFor(() => expect(unlink).toHaveLength(1));
  });

  it('does not unlink when the dialog is dismissed', async () => {
    respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
    const unlink = capture('/api/steam/unlink', 'post', steamStatus());
    renderWithClient(<AccountPanel status={status} />);

    await userEvent.click(screen.getByRole('button', { name: 'Unlink' }));
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    expect(unlink).toHaveLength(0);
  });
});
