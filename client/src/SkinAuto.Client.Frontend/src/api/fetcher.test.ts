import { afterEach, describe, expect, it, vi } from 'vitest';
import { setViewedProfile } from '../profileScope';
import { exportBackup, exportList, importList } from './fileTransfer';
import { apiFetch } from './fetcher';

afterEach(() => {
  vi.restoreAllMocks();
  setViewedProfile(null);
});

describe('apiFetch', () => {
  function mockFetch(status: number, body: unknown, ok = status < 400) {
    return vi.spyOn(globalThis, 'fetch').mockResolvedValue({
      ok,
      status,
      json: async () => body,
      blob: async () => body
    } as Response);
  }

  it('sends the local secret header and parses JSON', async () => {
    const fetchMock = mockFetch(200, { buying: true });

    await expect(apiFetch('/api/bot/status')).resolves.toEqual({ buying: true });
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/bot/status',
      expect.objectContaining({ headers: expect.objectContaining({ 'X-Local-Secret': expect.any(String) }) })
    );
  });

  it('addresses each request to the profile on screen', async () => {
    const fetchMock = mockFetch(200, []);
    setViewedProfile('p2');

    await apiFetch('/api/bot/purchases');

    expect(fetchMock).toHaveBeenCalledWith(
      expect.any(String),
      expect.objectContaining({ headers: expect.objectContaining({ 'X-Profile-Id': 'p2' }) })
    );
  });

  it('returns undefined for 204 responses', async () => {
    mockFetch(204, undefined);

    await expect(apiFetch('/api/buying/1', { method: 'DELETE' })).resolves.toBeUndefined();
  });

  it('throws the problem detail on error', async () => {
    mockFetch(400, { detail: 'bad thing' });

    await expect(apiFetch('/api/bot/buying/start')).rejects.toThrow('bad thing');
  });

  it('joins field errors when there is no detail', async () => {
    mockFetch(422, { errors: [{ message: 'field a' }, { message: 'field b' }] });

    await expect(apiFetch('/api/bot/buying/start')).rejects.toThrow('field a; field b');
  });

  it('falls back to the title', async () => {
    mockFetch(500, { title: 'Server error' });

    await expect(apiFetch('/api/bot/buying/start')).rejects.toThrow('Server error');
  });

  it('surfaces a bare string error body', async () => {
    mockFetch(400, 'Invalid passphrase or corrupted backup.');

    await expect(apiFetch('/api/backup/import')).rejects.toThrow('Invalid passphrase or corrupted backup.');
  });

  it('falls back to a generic message when the body is not JSON', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue({
      ok: false,
      status: 503,
      json: async () => {
        throw new Error('no json');
      }
    } as unknown as Response);

    await expect(apiFetch('/api/bot/buying/start')).rejects.toThrow(/failed with 503/);
  });

  it('exports a backup blob', async () => {
    const blob = new Blob(['data']);
    const fetchMock = mockFetch(200, blob);

    await expect(exportBackup('secret')).resolves.toBe(blob);
    expect(fetchMock).toHaveBeenCalledWith('/api/backup/export', expect.objectContaining({ method: 'POST' }));
  });

  it('throws the message when a backup export fails', async () => {
    mockFetch(400, 'Nothing to back up yet.');

    await expect(exportBackup('secret')).rejects.toThrow('Nothing to back up yet.');
  });

  it('moves a list file each way', async () => {
    const fetchMock = mockFetch(200, { count: 2 });

    await exportList('selling');
    await expect(importList('buying', 'file')).resolves.toEqual({ count: 2 });
    expect(fetchMock).toHaveBeenCalledWith('/api/selling/export', expect.anything());
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/buying/import',
      expect.objectContaining({ method: 'POST', body: 'file' })
    );
  });
});
