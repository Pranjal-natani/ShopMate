import { ReversedBadge } from '@/components/common/StatusBadges';
import { cn } from '@/lib/utils';
import { formatMoney } from '@/utils/format';

/** A payment amount; a reversed payment is struck through and labelled, because it no longer counts. */
export function PaymentAmount({ amount, isReversed, className }: { amount: number; isReversed: boolean; className?: string }) {
  if (!isReversed) return <span className={cn('tabular font-medium text-emerald-700', className)}>{formatMoney(amount)}</span>;
  return (
    <span className="inline-flex items-center gap-1.5">
      <ReversedBadge />
      <span className={cn('tabular text-muted-foreground line-through', className)} title="Reversed: not counted">
        {formatMoney(amount)}
      </span>
    </span>
  );
}
