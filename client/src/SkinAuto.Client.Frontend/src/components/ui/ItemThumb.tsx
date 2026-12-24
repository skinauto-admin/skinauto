import { useState } from 'react';
import { cn } from './utils';

interface ItemThumbProps {
  src: string | null;
  hashName: string;
  size?: number;
  className?: string;
}

function initials(hashName: string): string {
  const letters = hashName.replace(/[^a-zA-Z]/g, '');
  return (letters.slice(0, 2) || '?').toUpperCase();
}

export function ItemThumb({ src, hashName, size = 40, className }: ItemThumbProps) {
  const [failed, setFailed] = useState(false);

  // Reset failure state when the item changes so a new image gets a fresh try (adjust-state-during-render pattern).
  const [seen, setSeen] = useState(src);
  if (seen !== src) {
    setSeen(src);
    setFailed(false);
  }

  const box = cn('shrink-0 overflow-hidden rounded-control border border-border bg-surface-muted', className);
  const style = { width: size, height: size };

  if (failed || !src) {
    return (
      <div className={cn(box, 'flex items-center justify-center')} style={style} aria-hidden="true">
        <span className="text-[10px] font-semibold tracking-wide text-muted">{initials(hashName)}</span>
      </div>
    );
  }

  return (
    <div className={box} style={style}>
      <img src={src} alt="" loading="lazy" onError={() => setFailed(true)} className="h-full w-full object-cover" />
    </div>
  );
}
