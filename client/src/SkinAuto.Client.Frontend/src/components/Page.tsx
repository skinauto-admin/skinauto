import type { ReactNode } from 'react';

interface PageProps {
  title: string;
  description?: string;
  actions?: ReactNode;
  children: ReactNode;
  // When true the body fills the viewport as a single flex column (no page-level scroll); use for pages whose
  // content owns its own scroll region so there is only ever one scrollbar.
  fill?: boolean;
}

export function Page({ title, description, actions, children, fill = false }: PageProps) {
  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <header className="flex h-16 shrink-0 items-center justify-between gap-4 border-b border-border bg-surface px-5 lg:px-8">
        <div className="min-w-0">
          <h1 className="truncate text-lg font-semibold tracking-tight text-ink">{title}</h1>
          {description && <p className="truncate text-xs text-muted">{description}</p>}
        </div>
        {actions && <div className="flex shrink-0 items-center gap-2">{actions}</div>}
      </header>
      {fill ? (
        <div className="mx-auto flex min-h-0 w-full max-w-6xl flex-1 flex-col px-5 py-4 lg:px-8 short:py-3!">
          {children}
        </div>
      ) : (
        <div className="flex-1 overflow-y-auto">
          <div className="mx-auto w-full max-w-6xl px-5 pt-4 pb-6 lg:px-8 lg:pb-8">{children}</div>
        </div>
      )}
    </div>
  );
}
