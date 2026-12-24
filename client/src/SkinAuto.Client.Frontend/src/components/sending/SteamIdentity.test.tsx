import { cleanup, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { renderWithClient } from '../../test/renderWithClient';
import { SteamIdentity } from './SteamIdentity';

afterEach(cleanup);

describe('SteamIdentity', () => {
  it('renders the avatar, profile name, and steam id', () => {
    renderWithClient(
      <SteamIdentity
        steamId="76561197960287930"
        profileName="robot123"
        avatarUrl="https://avatars.example/a_medium.jpg"
        statusLabel="Linked"
      />
    );

    expect(screen.getByText('robot123')).toBeInTheDocument();
    expect(screen.getByText('76561197960287930')).toBeInTheDocument();
    expect(screen.getByText('Linked')).toBeInTheDocument();
    expect(screen.getByRole('presentation')).toHaveAttribute('src', 'https://avatars.example/a_medium.jpg');
  });

  it('falls back to initials and shows the id when there is no avatar or name', () => {
    renderWithClient(
      <SteamIdentity steamId="76561197960287930" profileName={null} avatarUrl={null} statusLabel="Connected" />
    );

    expect(screen.queryByRole('presentation')).not.toBeInTheDocument();
    expect(screen.getByText('76')).toBeInTheDocument();
    expect(screen.getByText('76561197960287930')).toBeInTheDocument();
  });
});
