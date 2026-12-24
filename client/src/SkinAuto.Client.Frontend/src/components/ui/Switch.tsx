import type { ReactNode } from 'react';
import { cn } from './utils';

interface SwitchProps {
  checked: boolean;
  onChange: () => void;
  label?: ReactNode;
  title?: string;
  ariaLabel?: string;
  disabled?: boolean;
  className?: string;
}

export function Switch({ checked, onChange, label, title, ariaLabel, disabled, className }: SwitchProps) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={ariaLabel}
      onClick={onChange}
      title={title}
      disabled={disabled}
      className={cn(
        'group inline-flex shrink-0 items-center gap-2 rounded-full outline-none',
        'focus-visible:ring-2 focus-visible:ring-ring/50 focus-visible:ring-offset-2 focus-visible:ring-offset-surface',
        'disabled:pointer-events-none disabled:opacity-50',
        className
      )}
    >
      <span
        className={cn(
          'relative flex h-5 w-9 shrink-0 items-center rounded-full p-0.5 transition-colors',
          checked ? 'bg-primary group-hover:bg-primary-hover' : 'bg-border-strong group-hover:bg-muted/40'
        )}
      >
        <span
          className={cn(
            'h-4 w-4 rounded-full bg-white shadow-soft transition-transform duration-200 ease-out',
            'group-active:scale-95',
            checked ? 'translate-x-4' : 'translate-x-0'
          )}
        />
      </span>
      {label != null && (
        <span className={cn('text-xs font-medium transition-colors', checked ? 'text-primary' : 'text-muted')}>
          {label}
        </span>
      )}
    </button>
  );
}
