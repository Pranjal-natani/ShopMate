import { Link } from 'react-router-dom';
import { PaymentMethodBadge, ReversedBadge } from '@/components/common/StatusBadges';
import { DataTable } from '@/components/tables/DataTable';
import { sortPaymentsNewestFirst } from '@/features/ledger/sorting';
import type { PaymentResponse } from '@/types/api';
import { formatDate, formatDateTime, formatMoney } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

/** Recorded payments and the sales each one was applied to (oldest sale first, as allocated by the server). */
export function PaymentsHistoryTable({
  payments,
  saleLink,
  paymentLink,
}: {
  payments: PaymentResponse[];
  saleLink?: (saleId: number) => string;
  paymentLink?: (paymentId: number) => string;
}) {
  return (
    <DataTable
      rows={sortPaymentsNewestFirst(payments)}
      rowKey={(payment) => payment.paymentId}
      emptyTitle="No payments recorded yet"
      columns={[
        {
          key: 'id',
          header: 'Payment',
          cell: (payment) =>
            paymentLink ? (
              <Link to={paymentLink(payment.paymentId)} className="font-medium text-primary hover:underline">
                {paymentRef(payment.paymentId)}
              </Link>
            ) : (
              <span className="font-medium">{paymentRef(payment.paymentId)}</span>
            ),
        },
        { key: 'date', header: 'Payment date', cell: (payment) => formatDate(payment.paymentDate) },
        {
          key: 'method',
          header: 'Method',
          cell: (payment) => (
            <span className="inline-flex flex-wrap items-center gap-1.5">
              <PaymentMethodBadge method={payment.method} />
              {payment.isReversed && <ReversedBadge />}
            </span>
          ),
        },
        {
          key: 'amount',
          header: 'Amount',
          align: 'right',
          cell: (payment) =>
            payment.isReversed ? (
              <span className="tabular text-muted-foreground line-through" title="Reversed: not counted">
                {formatMoney(payment.amount)}
              </span>
            ) : (
              <span className="font-medium text-emerald-700">{formatMoney(payment.amount)}</span>
            ),
        },
        {
          key: 'allocations',
          header: 'Applied to',
          className: 'whitespace-normal',
          cell: (payment) =>
            payment.isReversed ? (
              <span className="block text-xs text-destructive">
                Reversed {formatDateTime(payment.reversedAt)}
                {payment.reversalReason && <span className="block text-muted-foreground">Reason: {payment.reversalReason}</span>}
              </span>
            ) : payment.allocations.length === 0 ? (
              <span className="text-muted-foreground">—</span>
            ) : (
              <div className="flex flex-wrap gap-1.5">
                {payment.allocations.map((allocation) => (
                  <span key={allocation.saleId} className="inline-flex items-center gap-1 rounded-md bg-muted px-2 py-0.5 text-xs">
                    {saleLink ? (
                      <Link to={saleLink(allocation.saleId)} className="font-medium text-primary hover:underline">
                        {saleRef(allocation.saleId)}
                      </Link>
                    ) : (
                      <span className="font-medium">{saleRef(allocation.saleId)}</span>
                    )}
                    <span className="tabular text-muted-foreground">{formatMoney(allocation.amount)}</span>
                  </span>
                ))}
              </div>
            ),
        },
        { key: 'recorded', header: 'Recorded', hideOnMobile: true, cell: (payment) => <span className="text-muted-foreground">{formatDateTime(payment.recordedAt)}</span> },
      ]}
    />
  );
}
