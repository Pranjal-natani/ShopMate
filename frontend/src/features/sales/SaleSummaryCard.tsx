import type { ReactNode } from 'react';
import { InlineAlert } from '@/components/feedback/States';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { cn } from '@/lib/utils';
import type { CustomerResponse } from '@/types/api';
import { addDaysIso } from '@/utils/dates';
import { formatDate, formatMoney } from '@/utils/format';

const SALE_DUE_DAYS = 7;

/**
 * Customer, dates, sale total and the credit it leaves, with a warning when the total exceeds the available credit.
 * `children` are the actions and their messages, shown below the totals.
 */
export function SaleSummaryCard({
  customer,
  itemCount,
  today,
  total,
  overLimit,
  children,
}: {
  customer: CustomerResponse | null;
  itemCount: number;
  today: string;
  total: number;
  overLimit: boolean;
  children: ReactNode;
}) {
  const availableAfter = customer ? customer.availableCredit - total : null;
  return (
    <Card className="lg:sticky lg:top-20">
      <CardHeader>
        <CardTitle>Sale summary</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">
        <dl className="space-y-2.5 text-sm">
          <div className="flex justify-between gap-3">
            <dt className="text-muted-foreground">Customer</dt>
            <dd className="truncate text-right font-medium">{customer?.name ?? '—'}</dd>
          </div>
          <div className="flex justify-between gap-3">
            <dt className="text-muted-foreground">Items</dt>
            <dd>{itemCount}</dd>
          </div>
          <div className="flex justify-between gap-3">
            <dt className="text-muted-foreground">Sale date</dt>
            <dd>{formatDate(today)}</dd>
          </div>
          <div className="flex justify-between gap-3">
            <dt className="text-muted-foreground">Payment due</dt>
            <dd>{formatDate(addDaysIso(today, SALE_DUE_DAYS))}</dd>
          </div>
        </dl>
        <div className="space-y-2.5 border-t pt-4 text-sm">
          <div className="flex items-baseline justify-between gap-3">
            <span className="font-medium">Sale total</span>
            <span className={cn('tabular text-2xl font-semibold', overLimit && 'text-destructive')}>{formatMoney(total)}</span>
          </div>
          <div className="flex justify-between gap-3">
            <span className="text-muted-foreground">Available credit</span>
            <span className="tabular">{customer ? formatMoney(customer.availableCredit) : '—'}</span>
          </div>
          <div className="flex justify-between gap-3">
            <span className="text-muted-foreground">Available after this sale</span>
            <span className={cn('tabular font-medium', availableAfter !== null && availableAfter < 0 && 'text-destructive')}>
              {availableAfter === null ? '—' : formatMoney(availableAfter)}
            </span>
          </div>
        </div>

        {overLimit && customer && (
          <InlineAlert variant="danger" title="Not enough credit available">
            The total is {formatMoney(total - customer.availableCredit)} more than the available credit of {formatMoney(customer.availableCredit)}.
          </InlineAlert>
        )}
        {children}
        <p className="text-xs text-muted-foreground">Payment is due {SALE_DUE_DAYS} days after the sale date. This cannot be changed.</p>
      </CardContent>
    </Card>
  );
}
