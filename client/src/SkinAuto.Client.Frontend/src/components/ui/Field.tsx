import type { InputHTMLAttributes, KeyboardEvent, ReactNode, SelectHTMLAttributes, WheelEvent } from 'react';
import { useId } from 'react';
import { cn } from './utils';

const control =
  'w-full rounded-control border border-border bg-surface px-3 text-sm text-ink outline-none transition placeholder:text-muted focus-visible:border-primary focus-visible:ring-2 focus-visible:ring-ring/40';

const inputHeights = { sm: 'h-9', md: 'h-11' } as const;

interface FieldProps {
  label: string;
  hint?: string;
  children: (id: string) => ReactNode;
}

export function Field({ label, hint, children }: FieldProps) {
  const id = useId();
  return (
    <div className="space-y-1.5">
      <label htmlFor={id} className="block text-sm font-medium text-ink">
        {label}
      </label>
      {children(id)}
      {hint && <p className="text-xs leading-relaxed text-muted">{hint}</p>}
    </div>
  );
}

interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  inputSize?: keyof typeof inputHeights;
  onEnter?: () => void;
}

export function Input({ className, type, onWheel, onKeyDown, onEnter, inputSize = 'sm', ...props }: InputProps) {
  const handleWheel =
    type === 'number'
      ? (event: WheelEvent<HTMLInputElement>) => {
          event.currentTarget.blur();
          onWheel?.(event);
        }
      : onWheel;
  const handleKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    onKeyDown?.(event);
    if (onEnter && event.key === 'Enter' && !event.nativeEvent.isComposing) {
      event.preventDefault();
      onEnter();
    }
  };
  return (
    <input
      type={type}
      className={cn(control, inputHeights[inputSize], className)}
      onWheel={handleWheel}
      onKeyDown={handleKeyDown}
      {...props}
    />
  );
}

export function Select({ className, ...props }: SelectHTMLAttributes<HTMLSelectElement>) {
  return <select className={cn(control, inputHeights.sm, 'pr-8', className)} {...props} />;
}
