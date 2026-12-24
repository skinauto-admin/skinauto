import iconUrl from '../../assets/icon.png';
import { cn } from './utils';

export function Brandmark({ className }: { className?: string }) {
  return <img src={iconUrl} alt="" className={cn('shrink-0 rounded-control object-contain', className)} />;
}
