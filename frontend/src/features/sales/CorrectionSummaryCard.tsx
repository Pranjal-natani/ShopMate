import type { ReactNode } from 'react';
import { InlineAlert } from '@/components/feedback/States';
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from '@/components/ui/card';
import type { SaleDetailResponse } from '@/types/api';
import type { CorrectionSummary } from '@/utils/corrections';
import { formatMoney } from '@/utils/format';

const money = (value: number | null) => (value === null ? '—' : formatMoney(value));

export function SummaryRow({ label, value, strong = false }: { label: string; value: string; strong?: boolean }) {
  return (
    <div className="flex justify-between gap-4">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className={strong ? 'tabular font-semibold' : 'tabular'}>{value}</dd>
    </div>
  );
}

/**
 * The effect of the correction on the sale and the customer (previewed with the server's rules) and why it cannot be
 * saved yet. `children` (the reason field) follow the summary; `footer` holds the actions.
 */
export function CorrectionSummaryCard({
  sale,
  summary,
  unchanged,
  children,
  footer,
}: {
  sale: SaleDetailResponse;
  summary: CorrectionSummary;
  unchanged: boolean;
  children: ReactNode;
  footer: ReactNode;
}) {
  return (
    <div className="lg:sticky lg:top-20 lg:self-start">
      <Card>
        <CardHeader>
          <CardTitle>Correction summary</CardTitle>
          <CardDescription>Payments already applied to this sale stay unchanged.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <dl className="space-y-2 text-sm">
            <SummaryRow label="Original total" value={formatMoney(sale.totalAmount)} />
            <SummaryRow label="Corrected total" value={money(summary.newTotal)} strong />
            <SummaryRow
              label="Difference"
              value={summary.difference === null ? '—' : `${summary.difference > 0 ? '+' : ''}${formatMoney(summary.difference)}`}
            />
            <SummaryRow label="Already paid" value={formatMoney(sale.paidAmount)} />
            <SummaryRow label="Sale outstanding after" value={money(summary.saleOutstandingAfter)} />
            <div className="border-t pt-2" />
            <SummaryRow label="Customer outstanding after" value={money(summary.customerOutstandingAfter)} />
            <SummaryRow label="Available credit after" value={money(summary.availableCreditAfter)} />
          </dl>
          {summary.problem && (
            <InlineAlert variant="danger" title="This correction is not allowed">
              {summary.problem}
            </InlineAlert>
          )}
          {unchanged && <p className="text-xs text-muted-foreground">Change a quantity, price or product to correct the sale.</p>}
          {children}
        </CardContent>
        <CardFooter className="flex-col items-stretch gap-2">{footer}</CardFooter>
      </Card>
    </div>
  );
}
