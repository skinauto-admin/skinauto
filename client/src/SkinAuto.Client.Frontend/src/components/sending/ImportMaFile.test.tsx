import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import { getGetSteamStatusQueryKey } from '../../api/generated/steam/steam';
import { steamStatus } from '../../test/fixtures';
import { capture, fail } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { ImportMaFile } from './ImportMaFile';
import { LinkAuthenticator } from './LinkAuthenticator';

afterEach(cleanup);

const linked = steamStatus({ steamId: '76561198000000104', profileName: null, backupsAcknowledged: false });

const plainMaFile = new File(['{"shared_secret":"x"}'], '76561198000000104.maFile');
const encryptedMaFile = new File(['c2VjcmV0'], '76561198000000104.maFile');
const manifest = new File(['{"encrypted":true,"entries":[]}'], 'manifest.json');

const consent = () => userEvent.click(screen.getByLabelText('I understand and accept the risk'));

describe('ImportMaFile', () => {
  it('imports a plain maFile once consented and stores the status it returns', async () => {
    const importMaFile = capture('/api/steam/authenticator/import', 'post', linked);
    const { queryClient } = renderWithClient(<ImportMaFile onCancel={() => {}} />);

    await userEvent.upload(screen.getByLabelText('.maFile'), plainMaFile);
    const submit = screen.getByRole('button', { name: 'Import authenticator' });
    expect(submit).toBeDisabled();
    await consent();
    await userEvent.click(submit);

    await waitFor(() =>
      expect(importMaFile).toEqual([
        { maFile: '{"shared_secret":"x"}', fileName: '76561198000000104.maFile', manifest: null, passphrase: null }
      ])
    );
    await waitFor(() => expect(queryClient.getQueryData(getGetSteamStatusQueryKey())).toEqual(linked));
    expect(screen.queryByLabelText('SDA passphrase')).not.toBeInTheDocument();
  });

  it('asks for the manifest and passphrase when the maFile is encrypted', async () => {
    const importMaFile = capture('/api/steam/authenticator/import', 'post', linked);
    renderWithClient(<ImportMaFile onCancel={() => {}} />);

    await userEvent.upload(screen.getByLabelText('.maFile'), encryptedMaFile);
    await consent();
    const submit = screen.getByRole('button', { name: 'Import authenticator' });
    expect(await screen.findByText(/This .maFile is encrypted/)).toBeInTheDocument();
    expect(submit).toBeDisabled();

    await userEvent.upload(screen.getByLabelText('manifest.json'), manifest);
    await userEvent.type(screen.getByLabelText('SDA passphrase'), 'hunter2');
    await userEvent.click(submit);

    await waitFor(() =>
      expect(importMaFile).toEqual([
        {
          maFile: 'c2VjcmV0',
          fileName: '76561198000000104.maFile',
          manifest: '{"encrypted":true,"entries":[]}',
          passphrase: 'hunter2'
        }
      ])
    );
  });

  it('shows why the import was refused', async () => {
    fail('/api/steam/authenticator/import', "Steam didn't accept this .maFile's authenticator.", 500, 'post');
    renderWithClient(<ImportMaFile onCancel={() => {}} />);

    await userEvent.upload(screen.getByLabelText('.maFile'), plainMaFile);
    await consent();
    await userEvent.click(screen.getByRole('button', { name: 'Import authenticator' }));

    expect(await screen.findByText("Steam didn't accept this .maFile's authenticator.")).toBeInTheDocument();
  });

  it('is reached from the link panel and goes back to it', async () => {
    renderWithClient(<LinkAuthenticator />);

    await userEvent.click(screen.getByRole('button', { name: 'Import .maFile instead' }));
    expect(screen.getByText('Import a .maFile')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(screen.getByRole('button', { name: 'Enable auto-confirm' })).toBeInTheDocument();
  });
});
