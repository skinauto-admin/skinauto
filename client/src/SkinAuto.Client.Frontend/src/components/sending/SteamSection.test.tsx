import { cleanup, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import type { SteamStatusResponse } from '../../api/generated/model';
import { respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { SteamSection } from './SteamSection';

afterEach(cleanup);

function setup(status: SteamStatusResponse) {
  respond('/api/steam/status', status);
  respond('/api/steam/login/qr', { challengeUrl: 'steam://x' }, 'post');
  respond('/api/steam/login/poll', { completed: false, newChallengeUrl: null, expired: false, refused: null });
  respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
  respond('/api/trade-log', []);
  return renderWithClient(<SteamSection />);
}

describe('SteamSection', () => {
  it('shows the connect flow when there is no session', async () => {
    setup({
      connected: false,
      linked: false,
      steamId: null,
      profileName: null,
      avatarUrl: null,
      backupsAcknowledged: false
    });

    expect(await screen.findByText('Connect Steam')).toBeInTheDocument();
  });

  it('offers to enable auto-confirm when connected but not linked', async () => {
    setup({
      connected: true,
      linked: false,
      steamId: '1',
      profileName: null,
      avatarUrl: null,
      backupsAcknowledged: false
    });

    expect(await screen.findByText('Steam connected')).toBeInTheDocument();
    expect(screen.getByText('Enable auto-confirm (optional)')).toBeInTheDocument();
  });

  it('shows the backup gate when linked but backups are not acknowledged', async () => {
    setup({
      connected: true,
      linked: true,
      steamId: '1',
      profileName: null,
      avatarUrl: null,
      backupsAcknowledged: false
    });

    expect(await screen.findByText('Save your backups')).toBeInTheDocument();
  });

  it('shows the account panel and trade log once fully linked', async () => {
    setup({
      connected: true,
      linked: true,
      steamId: '1',
      profileName: null,
      avatarUrl: null,
      backupsAcknowledged: true
    });

    expect(await screen.findByText('Linked account')).toBeInTheDocument();
    expect(screen.getByText('Confirmations')).toBeInTheDocument();
  });
});
