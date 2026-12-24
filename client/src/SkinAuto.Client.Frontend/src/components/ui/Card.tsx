import type { HTMLAttributes, ReactNode } from 'react';
import { cn } from './utils';

export function Card({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
  return <div className={cn('rounded-card border border-border bg-surface shadow-card', className)} {...props} />;
}

interface PanelProps {
  title: string;
  description?: string;
  icon?: ReactNode;
  action?: ReactNode;
  children: ReactNode;
  className?: string;
  bodyClassName?: string;
}

export function Panel({ title, description, icon, action, children, className, bodyClassName }: PanelProps) {
  return (
    <Card className={cn('flex flex-col', className)}>
      {/* Top-aligned only with a description: a lone title centres on the action buttons beside it. */}
      <div
        className={cn(
          'flex justify-between gap-4 border-b border-border px-5 py-4',
          description ? 'items-start' : 'items-center'
        )}
      >
        <div className="flex min-w-0 items-center gap-3">
          {icon && <span className="text-primary">{icon}</span>}
          <div className="min-w-0">
            <h2 className="truncate text-sm font-semibold text-ink">{title}</h2>
            {description && <p className="mt-0.5 text-xs text-muted">{description}</p>}
          </div>
        </div>
        {action}
      </div>
      <div className={cn('p-5', bodyClassName)}>{children}</div>
    </Card>
  );
}
