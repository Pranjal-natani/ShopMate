import { ArrowDownLeft, ArrowUpRight } from 'lucide-react';
import { Link } from 'react-router-dom';
import { CorrectedBadge, PaymentMethodBadge, ReversedBadge, SaleStatusBadge } from '@/components/common/StatusBadges';
import { DataTable } from '@/components/tables/DataTable';
import type { LedgerResponse } from '@/types/api';
import { formatDate, formatMoney } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

interface Entry {
  key: string;
  date: string;
  order: number;
  kind: 'sale' | 'payment';
  id: number;
  description: string;
  debit: number | null;
  credit: number | null;
  ledger: LedgerResponse['purchases'][number] | LedgerResponse['payments'][number];
}

export function TransactionHistory({ ledger, saleLink }: { ledger: LedgerResponse; saleLink?: (saleId: number) => string }) {
  const entries: Entry[] = [
    ...ledger.purchases.map((sale) => ({
      key: `s-${sale.saleId}`,
      date: sale.saleDate,
      order: 0,
      kind: 'sale' as const,
      id: sale.saleId,
      description: `Credit purchase · ${sale.items.length} item${sale.items.length === 1 ? '' : 's'} · due ${formatDate(sale.dueDate)}`,
      debit: sale.totalAmount,
      credit: null,
      ledger: sale,
    })),
    ...ledger.payments.map((payment) => ({
      key: `p-${payment.paymentId}`,
      date: payment.paymentDate,
      order: 1,
      kind: 'payment' as const,
      id: payment.paymentId,
      description: payment.isReversed
        ? `Payment reversed${payment.reversalReason ? ` · ${payment.reversalReason}` : ''} · not counted`
        : `Payment · applied to ${payment.allocations.map((a) => saleRef(a.saleId)).join(', ') || '—'}`,
      debit: null,
      credit: payment.amount,
      ledger: payment,
    })),
  ].sort((a, b) => (a.date === b.date ? (a.order === b.order ? b.id - a.id : b.order - a.order) : a.date < b.date ? 1 : -1));

  return (
    <DataTable
      rows={entries}
      rowKey={(entry) => entry.key}
      emptyTitle="No transactions yet"
      columns={[
        { key: 'date', header: 'Date', cell: (entry) => formatDate(entry.date) },
        {
          key: 'description',
          header: 'Transaction',
          className: 'whitespace-normal min-w-56',
          cell: (entry) => (
            <div className="flex items-start gap-2">
              <span className={entry.kind === 'sale' ? 'mt-0.5 text-amber-600' : 'mt-0.5 text-emerald-600'}>
                {entry.kind === 'sale' ? <ArrowUpRight className="size-4" aria-label="Purchase" /> : <ArrowDownLeft className="size-4" aria-label="Payment" />}
              </span>
              <span>
                {entry.kind === 'sale' && saleLink ? (
                  <Link to={saleLink(entry.id)} className="font-medium text-primary hover:underline">
                    {saleRef(entry.id)}
                  </Link>
                ) : (
                  <span className="font-medium">
                    {entry.kind === 'sale' ? saleRef(entry.id) : paymentRef(entry.id)}
                  </span>
                )}
                <span className="block text-xs text-muted-foreground">{entry.description}</span>
              </span>
            </div>
          ),
        },
        {
          key: 'status',
          header: 'Details',
          hideOnMobile: true,
          cell: (entry) =>
            'status' in entry.ledger ? (
              <span className="inline-flex flex-wrap items-center gap-1.5">
                <SaleStatusBadge status={entry.ledger.status} isOverdue={entry.ledger.isOverdue} />
                <CorrectedBadge count={entry.ledger.correctionCount} />
              </span>
            ) : (
              <span className="inline-flex flex-wrap items-center gap-1.5">
                <PaymentMethodBadge method={entry.ledger.method} />
                {entry.ledger.isReversed && <ReversedBadge />}
              </span>
            ),
        },
        { key: 'debit', header: 'Purchase', align: 'right', cell: (entry) => (entry.debit === null ? '' : <span className="text-amber-700">{formatMoney(entry.debit)}</span>) },
        {
          key: 'credit',
          header: 'Payment',
          align: 'right',
          cell: (entry) =>
            entry.credit === null ? (
              ''
            ) : 'isReversed' in entry.ledger && entry.ledger.isReversed ? (
              <span className="text-muted-foreground line-through" title="Reversed: not counted">
                {formatMoney(entry.credit)}
              </span>
            ) : (
              <span className="text-emerald-700">{formatMoney(entry.credit)}</span>
            ),
        },
      ]}
    />
  );
}
