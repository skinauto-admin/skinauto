import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { StatusPill } from '../ui/StatusPill';

function initials(name: string | null, steamId: string | null): string {
  const source = (name ?? steamId ?? '?').replace(/[^a-zA-Z0-9]/g, '');
  return (source.slice(0, 2) || '?').toUpperCase();
}

export function SteamIdentity({
  steamId,
  profileName,
  avatarUrl,
  statusLabel
}: {
  steamId?: string | null;
  profileName?: string | null;
  avatarUrl?: string | null;
  statusLabel: string;
}) {
  const { t } = useTranslation();
  const [failed, setFailed] = useState(false);
  const name = profileName?.trim() || null;
  const primary = name ?? steamId ?? t('sending.status.unknownAccount');
  const secondary = name && steamId ? steamId : null;

  return (
    <div className="flex items-center gap-3 rounded-card border border-border bg-surface-muted/40 p-3">
      <div className="h-11 w-11 shrink-0 overflow-hidden rounded-full border border-border bg-surface-muted">
        {avatarUrl && !failed ? (
          <img
            src={avatarUrl}
            alt=""
            loading="lazy"
            onError={() => setFailed(true)}
            className="h-full w-full object-cover"
          />
        ) : (
          <div className="flex h-full w-full items-center justify-center text-xs font-semibold text-muted">
            {initials(name, steamId ?? null)}
          </div>
        )}
      </div>
      <div className="min-w-0 flex-1">
        <p className="truncate text-sm font-semibold text-ink">{primary}</p>
        {secondary && <p className="truncate font-mono text-xs text-muted">{secondary}</p>}
      </div>
      <StatusPill tone="positive">{statusLabel}</StatusPill>
    </div>
  );
}
