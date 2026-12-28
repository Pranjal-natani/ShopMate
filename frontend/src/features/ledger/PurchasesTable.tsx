import { ChevronDown, ChevronRight } from 'lucide-react';
import { Fragment, useState } from 'react';
import { Link } from 'react-router-dom';
import { CorrectedBadge, PaymentMethodBadge, ReversedBadge, SaleStatusBadge } from '@/components/common/StatusBadges';
import { EmptyState } from '@/components/feedback/States';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { SaleItemsTable } from '@/features/ledger/SaleItemsTable';
import { sortSalesNewestFirst } from '@/features/ledger/sorting';
import type { SaleDetailResponse } from '@/types/api';
import { formatDate, formatMoney } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

export function PurchasesTable({ sales, saleLink, emptyText = 'No credit purchases yet.' }: { sales: SaleDetailResponse[]; saleLink?: (saleId: number) => string; emptyText?: string }) {
  const [expanded, setExpanded] = useState<number | null>(null);
  if (sales.length === 0) return <EmptyState title={emptyText} />;
  const rows = sortSalesNewestFirst(sales);

  return (
    <Table>
      <TableHeader>
        <TableRow className="hover:bg-transparent">
          <TableHead className="w-8" />
          <TableHead>Sale</TableHead>
          <TableHead>Sale date</TableHead>
          <TableHead>Due date</TableHead>
          <TableHead className="text-right">Total</TableHead>
          <TableHead className="text-right">Paid</TableHead>
          <TableHead className="text-right">Outstanding</TableHead>
          <TableHead>Payment</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {rows.map((sale) => {
          const open = expanded === sale.saleId;
          return (
            <Fragment key={sale.saleId}>
              <TableRow className="cursor-pointer" onClick={() => setExpanded(open ? null : sale.saleId)} aria-expanded={open}>
                <TableCell className="pr-0">
                  <button type="button" aria-label={open ? 'Hide items' : 'Show items'} className="rounded p-0.5 text-muted-foreground hover:text-foreground">
                    {open ? <ChevronDown className="size-4" /> : <ChevronRight className="size-4" />}
                  </button>
                </TableCell>
                <TableCell className="font-medium">
                  {saleLink ? (
                    <Link to={saleLink(sale.saleId)} className="text-primary hover:underline" onClick={(event) => event.stopPropagation()}>
                      {saleRef(sale.saleId)}
                    </Link>
                  ) : (
                    saleRef(sale.saleId)
                  )}
                  <span className="ml-2 text-xs font-normal text-muted-foreground">{sale.items.length} item{sale.items.length === 1 ? '' : 's'}</span>
                </TableCell>
                <TableCell>{formatDate(sale.saleDate)}</TableCell>
                <TableCell className={sale.isOverdue ? 'font-medium text-destructive' : undefined}>{formatDate(sale.dueDate)}</TableCell>
                <TableCell className="tabular text-right">{formatMoney(sale.totalAmount)}</TableCell>
                <TableCell className="tabular text-right text-emerald-700">{formatMoney(sale.paidAmount)}</TableCell>
                <TableCell className="tabular text-right font-medium">{formatMoney(sale.outstandingAmount)}</TableCell>
                <TableCell>
                  <span className="inline-flex flex-wrap items-center gap-1.5">
                    <SaleStatusBadge status={sale.status} isOverdue={sale.isOverdue} />
                    <CorrectedBadge count={sale.correctionCount} />
                  </span>
                </TableCell>
              </TableRow>
              {open && (
                <TableRow className="bg-muted/30 hover:bg-muted/30">
                  <TableCell colSpan={8} className="p-0 whitespace-normal">
                    <div className="grid gap-4 p-4 lg:grid-cols-3">
                      <div className="overflow-hidden rounded-lg border bg-card lg:col-span-2">
                        <SaleItemsTable items={sale.items} total={sale.totalAmount} />
                      </div>
                      <div className="rounded-lg border bg-card p-4">
                        <p className="mb-2 text-sm font-medium">Payments applied</p>
                        {sale.allocations.length === 0 ? (
                          <p className="text-sm text-muted-foreground">No payments applied yet.</p>
                        ) : (
                          <ul className="space-y-2 text-sm">
                            {sale.allocations.map((allocation) => (
                              <li key={allocation.paymentId} className="flex items-center justify-between gap-2">
                                <span className="flex items-center gap-2">
                                  <PaymentMethodBadge method={allocation.method} />
                                  <span className="text-muted-foreground">
                                    {paymentRef(allocation.paymentId)} · {formatDate(allocation.paymentDate)}
                                  </span>
                                  {allocation.isReversed && <ReversedBadge />}
                                </span>
                                <span className={allocation.isReversed ? 'tabular text-muted-foreground line-through' : 'tabular font-medium'}>
                                  {formatMoney(allocation.amount)}
                                </span>
                              </li>
                            ))}
                          </ul>
                        )}
                      </div>
                    </div>
                  </TableCell>
                </TableRow>
              )}
            </Fragment>
          );
        })}
      </TableBody>
    </Table>
  );
}
