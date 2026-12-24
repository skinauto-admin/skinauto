import type { ReactNode } from 'react';
import { cn } from './utils';

type Tone = 'neutral' | 'positive' | 'warning' | 'danger';

const tones: Record<Tone, { wrap: string; dot: string }> = {
  neutral: { wrap: 'border border-border bg-surface-muted text-muted', dot: 'bg-muted' },
  positive: { wrap: 'bg-primary-soft text-primary', dot: 'bg-primary' },
  warning: { wrap: 'bg-warning-soft text-warning', dot: 'bg-warning' },
  danger: { wrap: 'bg-danger-soft text-danger', dot: 'bg-danger' }
};

export function StatusPill({ tone = 'neutral', children }: { tone?: Tone; children: ReactNode }) {
  const s = tones[tone];
  return (
    <span
      className={cn(
        'inline-flex h-6 shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full px-2.5 text-xs font-medium',
        s.wrap
      )}
    >
      <span className={cn('h-1.5 w-1.5 rounded-full', s.dot)} />
      {children}
    </span>
  );
}
