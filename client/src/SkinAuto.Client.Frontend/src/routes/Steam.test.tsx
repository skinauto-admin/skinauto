import { cleanup, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import type { BotStatusResponse, SteamStatusResponse } from '../api/generated/model';
import { botStatus } from '../test/fixtures';
import { respond } from '../test/http';
import { renderWithClient } from '../test/renderWithClient';
import { Steam } from './Steam';

afterEach(cleanup);

function setup(status: SteamStatusResponse, over: Partial<BotStatusResponse> = {}) {
  respond('/api/bot/status', botStatus({ dryRun: true, ...over }));
  respond('/api/steam/status', status);
  respond('/api/steam/login/qr', { challengeUrl: 'steam://x' }, 'post');
  respond('/api/steam/login/poll', { completed: false, newChallengeUrl: null, expired: false, refused: null });
  respond('/api/steam/login-code', { code: 'ABCDE', secondsRemaining: 20 });
  respond('/api/trade-log', []);
  return renderWithClient(<Steam />);
}

describe('Steam', () => {
  it('shows the connect flow when Steam is not connected', async () => {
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

  it('shows the account and dry-run pill once fully linked', async () => {
    setup({
      connected: true,
      linked: true,
      steamId: '1',
      profileName: null,
      avatarUrl: null,
      backupsAcknowledged: true
    });

    expect(await screen.findByText('Linked account')).toBeInTheDocument();
    expect(screen.getByText('Dry-run — confirmations are logged, not sent.')).toBeInTheDocument();
  });
});
