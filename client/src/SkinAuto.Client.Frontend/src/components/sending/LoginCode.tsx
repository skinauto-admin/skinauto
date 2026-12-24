import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { getGetSteamLoginCodeQueryKey, useGetSteamLoginCode } from '../../api/generated/steam/steam';
import { IconCheck, IconKey, IconSpinner } from '../icons';
import { Button } from '../ui/Button';
import { cn } from '../ui/utils';

const CODE_PERIOD_SECONDS = 30;

export function LoginCode() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [copied, setCopied] = useState(false);
  const [revealed, setRevealed] = useState(false);
  const [seconds, setSeconds] = useState<number | null>(null);
  const code = useGetSteamLoginCode({ query: { enabled: revealed, gcTime: 0, staleTime: 0 } });

  const barRef = useRef<HTMLDivElement>(null);

  const refetchRef = useRef(code.refetch);
  useEffect(() => {
    refetchRef.current = code.refetch;
  });

  const [shownAt, setShownAt] = useState(0);
  if (code.data && code.dataUpdatedAt !== shownAt) {
    setShownAt(code.dataUpdatedAt);
    setSeconds(code.data.secondsRemaining);
  }

  useLayoutEffect(() => {
    const bar = barRef.current;
    if (!code.data || !bar) {
      return;
    }
    const fill = Math.min(1, code.data.secondsRemaining / CODE_PERIOD_SECONDS);
    bar.style.transitionProperty = 'transform';
    bar.style.transitionTimingFunction = 'linear';
    bar.style.transitionDuration = '0s';
    bar.style.transform = `scaleX(${fill})`;
    void bar.offsetWidth; // commit the starting frame before the browser animates to empty
    bar.style.transitionDuration = `${code.data.secondsRemaining}s`;
    bar.style.transform = 'scaleX(0)';
  }, [code.data]);

  // Tick the whole-second label off a fixed deadline and refetch the moment the window rolls over.
  useEffect(() => {
    if (!revealed || !code.data) {
      return;
    }
    const deadline = Date.now() + code.data.secondsRemaining * 1000;
    const id = setInterval(() => {
      const left = Math.max(0, Math.ceil((deadline - Date.now()) / 1000));
      setSeconds(left);
      if (left <= 0) {
        clearInterval(id);
        void refetchRef.current();
      }
    }, 1000);
    return () => clearInterval(id);
  }, [revealed, code.data]);

  // Drop any cached window synchronously so a reveal always hits the server — gcTime:0 alone GCs too late (setTimeout).
  const reveal = () => {
    queryClient.removeQueries({ queryKey: getGetSteamLoginCodeQueryKey() });
    setRevealed(true);
  };

  const copy = () => {
    if (!code.data) {
      return;
    }
    void navigator.clipboard?.writeText(code.data.code);
    setCopied(true);
  };

  const displaySeconds = seconds ?? code.data?.secondsRemaining ?? null;
  const low = displaySeconds !== null && displaySeconds <= 5;

  return (
    <div className="space-y-2">
      <div className="flex items-center gap-2 text-sm font-medium text-ink">
        <IconKey className="h-4 w-4 text-primary" />
        {t('sending.loginCode.title')}
      </div>
      <p className="text-xs text-muted">{t('sending.loginCode.description')}</p>
      {!revealed ? (
        <Button size="sm" variant="secondary" onClick={reveal}>
          {t('sending.loginCode.reveal')}
        </Button>
      ) : code.isError ? (
        <p className="text-sm text-danger">{t('sending.loginCode.error')}</p>
      ) : code.isLoading ? (
        <div role="status" className="flex items-center gap-2 text-sm text-muted">
          <IconSpinner className="h-4 w-4 animate-spin text-primary" />
          {t('sending.loginCode.loading')}
        </div>
      ) : (
        <div className="space-y-1.5">
          <div className="flex items-center gap-3">
            <span className="rounded-control border border-border bg-surface-muted px-3 py-1.5 font-mono text-lg tracking-widest text-ink">
              {code.data?.code ?? '·····'}
            </span>
            {displaySeconds !== null && (
              <span className={cn('text-xs tabular-nums', low ? 'text-warning' : 'text-muted')}>
                {t('sending.loginCode.refreshesIn', { seconds: displaySeconds })}
              </span>
            )}
            <button type="button" onClick={copy} className="text-xs font-medium text-primary hover:underline">
              {copied ? (
                <span className="inline-flex items-center gap-1">
                  <IconCheck className="h-3.5 w-3.5" />
                  {t('sending.loginCode.copied')}
                </span>
              ) : (
                t('sending.loginCode.copy')
              )}
            </button>
          </div>
          <div className="h-1 w-40 overflow-hidden rounded-full bg-surface-muted">
            <div
              ref={barRef}
              data-testid="login-code-bar"
              className={cn('h-full w-full origin-left', low ? 'bg-warning' : 'bg-primary')}
            />
          </div>
        </div>
      )}
    </div>
  );
}
