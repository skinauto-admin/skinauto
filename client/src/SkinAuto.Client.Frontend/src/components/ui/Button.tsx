import type { ButtonHTMLAttributes } from 'react';
import { cn } from './utils';

type Variant = 'primary' | 'secondary' | 'ghost' | 'danger' | 'dangerOutline';
type Size = 'xs' | 'sm' | 'md';

interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: Variant;
  size?: Size;
}

const base =
  'inline-flex items-center justify-center gap-2 rounded-control font-medium whitespace-nowrap transition-colors outline-none focus-visible:ring-2 focus-visible:ring-ring/50 focus-visible:ring-offset-2 focus-visible:ring-offset-surface disabled:pointer-events-none disabled:opacity-50';

const sizes: Record<Size, string> = {
  xs: 'h-7 px-2.5 text-xs',
  sm: 'h-9 px-3 text-sm',
  md: 'h-11 px-4 text-sm'
};

const variants: Record<Variant, string> = {
  primary: 'bg-primary text-white shadow-soft hover:bg-primary-hover',
  secondary: 'border border-border-strong bg-surface text-ink hover:bg-surface-muted',
  ghost: 'text-ink-soft hover:bg-surface-muted',
  danger: 'bg-danger text-white hover:brightness-95',
  dangerOutline: 'border border-danger/40 bg-surface text-danger hover:bg-danger-soft'
};

export function Button({ variant = 'primary', size = 'sm', className, type = 'button', ...props }: ButtonProps) {
  return <button type={type} className={cn(base, sizes[size], variants[variant], className)} {...props} />;
}
