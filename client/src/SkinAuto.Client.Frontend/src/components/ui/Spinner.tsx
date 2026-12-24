import { cn } from './utils';

export function Spinner({ className, light }: { className?: string; light?: boolean }) {
  return (
    <span
      role="status"
      aria-label="Loading"
      className={cn(
        'inline-block animate-spin rounded-full border-2',
        light ? 'border-white/40 border-t-white' : 'border-primary/30 border-t-primary',
        className
      )}
    />
  );
}
