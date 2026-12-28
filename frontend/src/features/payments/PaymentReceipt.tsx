import { CheckCircle2, Undo2 } from 'lucide-react';
import { Link } from 'react-router-dom';
import { PaymentMethodBadge, ReversedBadge } from '@/components/common/StatusBadges';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import type { PaymentAllocationResponse, PaymentMethod } from '@/types/api';
import { formatDate, formatMoney } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

/** Receipt-style summary of a payment and how the server applied it to sales (FIFO). */
export function PaymentReceipt({
  paymentId,
  customerName,
  amount,
  method,
  paymentDate,
  allocations,
  outstandingAfter,
  saleLink,
  title,
  reversed = false,
}: {
  paymentId: number;
  customerName: string;
  amount: number;
  method: PaymentMethod;
  paymentDate: string;
  allocations: PaymentAllocationResponse[];
  outstandingAfter?: number;
  saleLink?: (saleId: number) => string;
  title?: string;
  /** A reversed payment: shown struck through; its allocations are history only. */
  reversed?: boolean;
}) {
  return (
    <div className="space-y-5">
      <div className="flex flex-col items-center text-center">
        <div className={reversed ? 'mb-2 flex size-12 items-center justify-center rounded-full bg-red-50 text-red-600' : 'mb-2 flex size-12 items-center justify-center rounded-full bg-emerald-50 text-emerald-600'}>
          {reversed ? <Undo2 className="size-6" /> : <CheckCircle2 className="size-6" />}
        </div>
        {title && <p className="font-medium">{title}</p>}
        <p className={reversed ? 'tabular mt-1 text-3xl font-semibold text-muted-foreground line-through' : 'tabular mt-1 text-3xl font-semibold text-emerald-700'}>{formatMoney(amount)}</p>
        {reversed && (
          <p className="mt-1">
            <ReversedBadge />
          </p>
        )}
        <p className="mt-1 text-sm text-muted-foreground">
          {paymentRef(paymentId)} from {customerName}
        </p>
      </div>
      <dl className="grid grid-cols-2 gap-3 rounded-lg bg-muted/50 p-4 text-sm sm:grid-cols-3">
        <div>
          <dt className="text-xs text-muted-foreground">Method</dt>
          <dd className="mt-1">
            <PaymentMethodBadge method={method} />
          </dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">Payment date</dt>
          <dd className="mt-1 font-medium">{formatDate(paymentDate)}</dd>
        </div>
        {outstandingAfter !== undefined && (
          <div>
            <dt className="text-xs text-muted-foreground">Outstanding after</dt>
            <dd className="tabular mt-1 font-medium">{formatMoney(outstandingAfter)}</dd>
          </div>
        )}
      </dl>
      <div>
        <p className="mb-2 text-sm font-medium">{reversed ? 'Was applied to (returned to these sales on reversal)' : 'Applied to sales (oldest first)'}</p>
        <div className="overflow-hidden rounded-lg border">
          <Table>
            <TableHeader>
              <TableRow className="hover:bg-transparent">
                <TableHead>Sale</TableHead>
                <TableHead className="text-right">Amount applied</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {allocations.map((allocation) => (
                <TableRow key={allocation.saleId}>
                  <TableCell>
                    {saleLink ? (
                      <Link to={saleLink(allocation.saleId)} className="font-medium text-primary hover:underline">
                        {saleRef(allocation.saleId)}
                      </Link>
                    ) : (
                      saleRef(allocation.saleId)
                    )}
                  </TableCell>
                  <TableCell className="tabular text-right font-medium">{formatMoney(allocation.amount)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      </div>
    </div>
  );
}
