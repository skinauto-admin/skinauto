import type { ImportListResponse } from './generated/model';
import { apiFetch, send } from './fetcher';

// The endpoints whose body is a file rather than JSON, which the spec cannot describe and orval therefore cannot call.
export type TradingList = 'buying' | 'selling';

export const exportList = async (list: TradingList) => (await send(`/api/${list}/export`)).blob();

// The file goes up as exported; the shell judges it, so a bad one comes back with the reason.
export const importList = (list: TradingList, file: string) =>
  apiFetch<ImportListResponse>(`/api/${list}/import`, { method: 'POST', body: file });

export const exportBackup = async (passphrase: string) =>
  (await send('/api/backup/export', { method: 'POST', body: JSON.stringify({ passphrase }) })).blob();
