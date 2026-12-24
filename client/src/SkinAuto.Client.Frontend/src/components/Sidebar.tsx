import { Link } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { useGetTradeLog } from '../api/generated/sending/sending';
import { BotControl } from './BotControl';
import { IconEye, IconPlug, IconSettings, IconShield, IconTag } from './icons';
import { ProfileSelector } from './profiles/ProfileSelector';
import { Brandmark } from './ui/Brandmark';
import { cn } from './ui/utils';
import { PUSH_FALLBACK_MS } from '../realtime';

const navItem =
  'relative flex items-center gap-3 rounded-control px-3 py-2 text-sm font-medium text-ink-soft transition-colors hover:bg-surface-muted [&.active]:bg-primary-soft [&.active]:text-primary';

export function Sidebar({ version }: { version?: string }) {
  const { t } = useTranslation();

  const tradeLog = useGetTradeLog({ query: { refetchInterval: PUSH_FALLBACK_MS } });
  const needsReview = (tradeLog.data ?? []).filter((entry) => entry.status === 'unmatched_held').length;

  return (
    <aside className="flex w-16 shrink-0 flex-col border-r border-border bg-surface lg:w-64">
      <div className="flex h-16 items-center gap-3 px-3 lg:px-5">
        <Brandmark className="h-9 w-9" />
        <div className="hidden min-w-0 lg:block">
          <p className="truncate text-sm font-semibold text-ink">{t('appName')}</p>
          {version && (
            <p className="truncate text-xs tabular-nums text-muted">v{version.split('.').slice(0, 3).join('.')}</p>
          )}
        </div>
      </div>

      <ProfileSelector />

      <nav className="flex flex-1 flex-col gap-1 px-2 pb-3 pt-2 lg:px-3">
        <Link
          to="/"
          activeOptions={{ exact: true }}
          title={t('nav.buying')}
          aria-label={t('nav.buying')}
          className={cn(navItem, 'justify-center lg:justify-start')}
        >
          <IconEye className="h-5 w-5 shrink-0" />
          <span className="hidden lg:inline">{t('nav.buying')}</span>
        </Link>
        <Link
          to="/selling"
          title={t('nav.selling')}
          aria-label={t('nav.selling')}
          className={cn(navItem, 'justify-center lg:justify-start')}
        >
          <IconTag className="h-5 w-5 shrink-0" />
          <span className="hidden lg:inline">{t('nav.selling')}</span>
        </Link>
        <Link
          to="/steam"
          title={t('nav.steam')}
          aria-label={t('nav.steam')}
          className={cn(navItem, 'justify-center lg:justify-start')}
        >
          <IconShield className="h-5 w-5 shrink-0" />
          <span className="hidden lg:inline">{t('nav.steam')}</span>
          {needsReview > 0 && (
            <span
              role="status"
              aria-label={t('nav.reviewBadge', { count: needsReview })}
              title={t('nav.reviewBadge', { count: needsReview })}
              className="absolute right-1.5 top-1.5 flex h-2.5 w-2.5"
            >
              <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-danger opacity-75" />
              <span className="relative inline-flex h-2.5 w-2.5 rounded-full bg-danger ring-2 ring-surface" />
            </span>
          )}
        </Link>
        <Link
          to="/operators"
          title={t('nav.operators')}
          aria-label={t('nav.operators')}
          className={cn(navItem, 'justify-center lg:justify-start')}
        >
          <IconPlug className="h-5 w-5 shrink-0" />
          <span className="hidden lg:inline">{t('nav.operators')}</span>
        </Link>
        <Link
          to="/settings"
          title={t('nav.settings')}
          aria-label={t('nav.settings')}
          className={cn(navItem, 'justify-center lg:justify-start')}
        >
          <IconSettings className="h-5 w-5 shrink-0" />
          <span className="hidden lg:inline">{t('nav.settings')}</span>
        </Link>
      </nav>

      <div className="border-t border-border p-2 lg:p-3">
        <BotControl />
      </div>
    </aside>
  );
}
