import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import * as fileTransfer from '../../api/fileTransfer';
import { steamStatus } from '../../test/fixtures';
import { capture, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { BackupGate } from './BackupGate';
import * as files from '../backup/backupFiles';

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe('BackupGate', () => {
  it('requires both backups before finishing', async () => {
    respond('/api/steam/revocation-code', { code: 'R12345' });
    vi.spyOn(fileTransfer, 'exportBackup').mockResolvedValue(new Blob(['x']));
    vi.spyOn(files, 'saveBlob').mockImplementation(async (content: Blob | (() => Promise<Blob>)) => {
      if (typeof content === 'function') await content();
      return true;
    });
    const ack = capture('/api/steam/backups/ack', 'post', steamStatus({ steamId: '1', profileName: null }));
    renderWithClient(<BackupGate />);

    const finish = screen.getByRole('button', { name: 'Finish linking' }) as HTMLButtonElement;
    expect(finish.disabled).toBe(true);

    await userEvent.click(screen.getByRole('button', { name: 'Reveal revocation code' }));
    expect(await screen.findByText('R12345')).toBeInTheDocument();

    await userEvent.click(screen.getByLabelText("I've saved the revocation code off this device"));
    expect(finish.disabled).toBe(true);

    await userEvent.type(screen.getByLabelText('Passphrase'), 'pw');
    await userEvent.click(screen.getByRole('button', { name: 'Export backup' }));

    await waitFor(() => expect(finish.disabled).toBe(false));
    await userEvent.click(finish);

    await waitFor(() => expect(ack).toHaveLength(1));
  });

  it('keeps export incomplete when the save dialog is cancelled', async () => {
    respond('/api/steam/revocation-code', { code: 'R12345' });
    vi.spyOn(fileTransfer, 'exportBackup').mockResolvedValue(new Blob(['x']));
    vi.spyOn(files, 'saveBlob').mockImplementation(async (content: Blob | (() => Promise<Blob>)) => {
      if (typeof content === 'function') await content();
      return false;
    });
    renderWithClient(<BackupGate />);

    const finish = screen.getByRole('button', { name: 'Finish linking' }) as HTMLButtonElement;
    await userEvent.type(screen.getByLabelText('Passphrase'), 'pw');
    await userEvent.click(screen.getByRole('button', { name: 'Export backup' }));

    await waitFor(() => expect(fileTransfer.exportBackup).toHaveBeenCalled());
    expect(finish.disabled).toBe(true);
  });
});
