import { cn } from '@/lib/utils';

export function LogoMark({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 32 32" className={cn('size-8', className)} aria-hidden>
      <rect width="32" height="32" rx="8" fill="#2563eb" />
      <path d="M9 12.5h14l-1.4 9.1a2 2 0 0 1-2 1.7h-7.2a2 2 0 0 1-2-1.7L9 12.5Z" fill="#fff" />
      <path d="M12.5 12.5V11a3.5 3.5 0 0 1 7 0v1.5" fill="none" stroke="#fff" strokeWidth="2" strokeLinecap="round" />
      <path d="m13.2 17.6 2 2 3.8-3.9" fill="none" stroke="#2563eb" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}

export function Logo({ inverted = false, subtitle }: { inverted?: boolean; subtitle?: string }) {
  return (
    <div className="flex items-center gap-2.5">
      <LogoMark />
      <div className="leading-tight">
        <p className={cn('text-base font-bold tracking-tight', inverted ? 'text-white' : 'text-foreground')}>ShopMate</p>
        {subtitle && <p className={cn('text-[11px]', inverted ? 'text-sidebar-muted' : 'text-muted-foreground')}>{subtitle}</p>}
      </div>
    </div>
  );
}
