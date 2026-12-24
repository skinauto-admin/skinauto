import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import { steamStatus } from '../../test/fixtures';
import { capture } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { ConnectedPanel } from './ConnectedPanel';

afterEach(cleanup);

describe('ConnectedPanel', () => {
  it('disconnects the steam session', async () => {
    const disconnect = capture(
      '/api/steam/unlink',
      'post',
      steamStatus({ connected: false, linked: false, steamId: null, profileName: null, backupsAcknowledged: false })
    );
    renderWithClient(<ConnectedPanel />);

    await userEvent.click(screen.getByRole('button', { name: 'Disconnect' }));

    await waitFor(() => expect(disconnect).toHaveLength(1));
  });

  it('shows the connected profile name and steam id', () => {
    renderWithClient(<ConnectedPanel steamId="76561197960287930" profileName="Trader" />);

    expect(screen.getByText('Trader')).toBeInTheDocument();
    expect(screen.getByText('76561197960287930')).toBeInTheDocument();
  });
});
