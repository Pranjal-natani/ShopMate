import { CustomerStatusBadge } from '@/components/common/StatusBadges';
import { InlineAlert } from '@/components/feedback/States';
import { cn } from '@/lib/utils';
import type { CustomerResponse } from '@/types/api';
import { formatMoney } from '@/utils/format';

export function CreditSummary({ customer, showEligibility = true }: { customer: CustomerResponse; showEligibility?: boolean }) {
  const usedPercent = customer.creditLimit > 0 ? Math.min(100, Math.round((customer.outstanding / customer.creditLimit) * 100)) : customer.outstanding > 0 ? 100 : 0;
  return (
    <div className="space-y-4">
      <div className="grid grid-cols-3 gap-3 text-center">
        <div className="rounded-lg bg-muted/60 px-2 py-3">
          <p className="text-xs text-muted-foreground">Credit limit</p>
          <p className="tabular mt-1 font-semibold">{formatMoney(customer.creditLimit)}</p>
        </div>
        <div className="rounded-lg bg-muted/60 px-2 py-3">
          <p className="text-xs text-muted-foreground">Outstanding</p>
          <p className={cn('tabular mt-1 font-semibold', customer.outstanding > 0 && 'text-amber-700')}>{formatMoney(customer.outstanding)}</p>
        </div>
        <div className="rounded-lg bg-muted/60 px-2 py-3">
          <p className="text-xs text-muted-foreground">Available</p>
          <p className={cn('tabular mt-1 font-semibold', customer.availableCredit > 0 ? 'text-emerald-700' : 'text-destructive')}>{formatMoney(customer.availableCredit)}</p>
        </div>
      </div>
      <div>
        <div className="mb-1 flex justify-between text-xs text-muted-foreground">
          <span>Credit used</span>
          <span className="tabular">{usedPercent}%</span>
        </div>
        <div className="h-2 overflow-hidden rounded-full bg-muted" role="progressbar" aria-valuenow={usedPercent} aria-valuemin={0} aria-valuemax={100} aria-label="Credit used">
          <div className={cn('h-full rounded-full', usedPercent >= 90 ? 'bg-destructive' : usedPercent >= 70 ? 'bg-warning' : 'bg-primary')} style={{ width: `${usedPercent}%` }} />
        </div>
      </div>
      {showEligibility && (
        <div className="flex items-center justify-between gap-2 text-sm">
          <span className="text-muted-foreground">Status</span>
          <CustomerStatusBadge status={customer.status} />
        </div>
      )}
      {showEligibility && customer.status !== 'ACTIVE' && (
        <InlineAlert variant="danger" title="Not eligible for credit purchases">
          This customer is {customer.status.toLowerCase()}. Only active customers can buy on credit.
        </InlineAlert>
      )}
      {showEligibility && customer.status === 'ACTIVE' && customer.availableCredit <= 0 && (
        <InlineAlert variant="warning" title="No credit available">
          The outstanding balance has reached the credit limit. A payment or a higher limit is needed first.
        </InlineAlert>
      )}
    </div>
  );
}
