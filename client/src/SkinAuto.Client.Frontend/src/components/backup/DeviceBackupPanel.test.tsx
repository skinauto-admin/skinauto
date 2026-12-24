import { QueryClient } from '@tanstack/react-query';
import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import * as fileTransfer from '../../api/fileTransfer';
import { steamStatus } from '../../test/fixtures';
import { capture, fail, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import * as files from './backupFiles';
import { DeviceBackupPanel } from './DeviceBackupPanel';

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe('DeviceBackupPanel', () => {
  it('exports and saves the backup, then reports success', async () => {
    const blob = new Blob(['x']);
    const exportBackup = vi.spyOn(fileTransfer, 'exportBackup').mockResolvedValue(blob);
    const save = vi.spyOn(files, 'saveBlob').mockImplementation(async (content: Blob | (() => Promise<Blob>)) => {
      if (typeof content === 'function') await content();
      return true;
    });
    renderWithClient(<DeviceBackupPanel />);

    const button = screen.getByRole('button', { name: 'Export backup' }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);

    await userEvent.type(screen.getAllByLabelText('Passphrase')[0], 'hunter2');
    await userEvent.click(button);

    await waitFor(() => expect(save).toHaveBeenCalledWith(expect.any(Function), 'skinauto-device-backup.encb'));
    expect(exportBackup).toHaveBeenCalledWith('hunter2');
    expect(await screen.findByText('Backup saved')).toBeInTheDocument();
  });

  it('does not report success when the save dialog is cancelled', async () => {
    vi.spyOn(fileTransfer, 'exportBackup').mockResolvedValue(new Blob(['x']));
    const save = vi.spyOn(files, 'saveBlob').mockImplementation(async (content: Blob | (() => Promise<Blob>)) => {
      if (typeof content === 'function') await content();
      return false;
    });
    renderWithClient(<DeviceBackupPanel />);

    await userEvent.type(screen.getAllByLabelText('Passphrase')[0], 'hunter2');
    await userEvent.click(screen.getByRole('button', { name: 'Export backup' }));

    await waitFor(() => expect(save).toHaveBeenCalled());
    expect(screen.queryByText('Backup saved')).not.toBeInTheDocument();
  });

  it('imports the selected file with the passphrase', async () => {
    const imports = capture('/api/backup/import', 'post', steamStatus({ steamId: '1', profileName: null }));
    renderWithClient(<DeviceBackupPanel />);

    const button = screen.getByRole('button', { name: 'Import backup' }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);
    expect(screen.getByText('No file chosen')).toBeInTheDocument();

    await userEvent.upload(screen.getByLabelText('Backup file'), new File(['abc'], 'b.encb'));
    expect(screen.getByText('b.encb')).toBeInTheDocument();

    await userEvent.type(screen.getAllByLabelText('Passphrase')[1], 'pw');
    await userEvent.click(button);

    await waitFor(() => expect(imports).toEqual([{ passphrase: 'pw', backup: btoa('abc') }]));
  });

  it('refreshes every query after an import, so restored profiles show without a restart', async () => {
    respond('/api/backup/import', steamStatus({ steamId: '1', profileName: null }), 'post');
    const invalidate = vi.spyOn(QueryClient.prototype, 'invalidateQueries');
    renderWithClient(<DeviceBackupPanel />);

    await userEvent.upload(screen.getByLabelText('Backup file'), new File(['abc'], 'b.encb'));
    await userEvent.type(screen.getAllByLabelText('Passphrase')[1], 'pw');
    await userEvent.click(screen.getByRole('button', { name: 'Import backup' }));

    await waitFor(() => expect(invalidate).toHaveBeenCalledWith());
  });

  it('shows an error when the import fails', async () => {
    fail('/api/backup/import', 'Invalid passphrase or corrupted backup.', 400, 'post');
    renderWithClient(<DeviceBackupPanel />);

    await userEvent.upload(screen.getByLabelText('Backup file'), new File(['abc'], 'b.encb'));
    await userEvent.type(screen.getAllByLabelText('Passphrase')[1], 'wrong');
    await userEvent.click(screen.getByRole('button', { name: 'Import backup' }));

    expect(await screen.findByText('Invalid passphrase or corrupted backup.')).toBeInTheDocument();
  });
});
