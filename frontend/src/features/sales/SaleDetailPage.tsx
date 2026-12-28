import { CheckCircle2, PencilLine, Plus } from 'lucide-react';
import { Link, useLocation, useParams } from 'react-router-dom';
import { DetailList } from '@/components/common/DetailList';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { CorrectedBadge, PaymentMethodBadge, ReversedBadge, SaleStatusBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, ErrorState, InlineAlert } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { CustomerName } from '@/features/customers/components/CustomerName';
import { SaleItemsTable } from '@/features/ledger/SaleItemsTable';
import { SaleCorrectionHistory } from '@/features/sales/SaleCorrectionHistory';
import { useSale, useSaleCorrections } from '@/features/sales/hooks';
import { readSaleNavigationState } from '@/features/sales/navigationState';
import NotFoundPage from '@/pages/errors/NotFoundPage';
import { ApiError } from '@/utils/errors';
import { formatDate, formatMoney } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

/**
 * One credit sale: item snapshots, amounts, due state and the payments applied to it.
 * Used by Shopkeeper, Staff and Customer (own sales only; others get 404 from the API).
 */
export default function SaleDetailPage({
  basePath,
  listPath,
  listLabel = 'Sales',
  customerBase,
  allowNewSale = true,
  canCorrect = false,
}: {
  basePath: string;
  listPath: string;
  listLabel?: string;
  customerBase?: string;
  allowNewSale?: boolean;
  /** Shopkeeper only: shows the Correct sale action and the correction history. */
  canCorrect?: boolean;
}) {
  const id = Number(useParams().saleId);
  const location = useLocation();
  const query = useSale(id);
  const corrections = useSaleCorrections(id, canCorrect && (query.data?.correctionCount ?? 0) > 0);

  if (!Number.isInteger(id) || id <= 0) return <NotFoundPage />;
  if (query.isPending) return <CardsSkeleton count={3} />;
  if (query.isError) {
    if (query.error instanceof ApiError && query.error.status === 404) return <NotFoundPage />;
    return <ErrorState error={query.error} onRetry={() => query.refetch()} />;
  }
  const sale = query.data;
  const { recorded: justRecorded, replayed, corrected: justCorrected } = readSaleNavigationState(location.state, sale.saleId);
  const fullyPaid = sale.status === 'PAID';

  return (
    <>
      <PageHeader
        title={saleRef(sale.saleId)}
        description={
          <span className="inline-flex flex-wrap items-center gap-1.5">
            <SaleStatusBadge status={sale.status} isOverdue={sale.isOverdue} />
            <CorrectedBadge count={sale.correctionCount} />
          </span>
        }
        breadcrumbs={[{ label: 'Dashboard', to: basePath }, { label: listLabel, to: listPath }, { label: saleRef(sale.saleId) }]}
        actions={
          <>
            {canCorrect &&
              (fullyPaid ? (
                <Button variant="outline" disabled title="A fully paid sale cannot be corrected. Reverse the payment applied to it first.">
                  <PencilLine /> Correct sale
                </Button>
              ) : (
                <LinkButton to={`${basePath}/sales/${sale.saleId}/correct`} variant="outline">
                  <PencilLine /> Correct sale
                </LinkButton>
              ))}
            {allowNewSale && (
              <LinkButton to={`${basePath}/sales/new`} variant="outline">
                <Plus /> New sale
              </LinkButton>
            )}
          </>
        }
      />

      {canCorrect && fullyPaid && (
        <InlineAlert variant="info" className="mb-6" title="This sale is fully paid">
          To correct it, first reverse the payment applied to it (open the payment below), then correct the sale and record the right payment.
        </InlineAlert>
      )}

      {justCorrected && (
        <InlineAlert variant="success" className="mb-6" title="Sale corrected">
          Total changed from {formatMoney(justCorrected.previousTotal)} to {formatMoney(justCorrected.newTotal)}. Customer outstanding now{' '}
          {formatMoney(justCorrected.customerOutstanding)}, available credit {formatMoney(justCorrected.customerAvailableCredit)}.
        </InlineAlert>
      )}

      {justRecorded && (
        <InlineAlert variant="success" className="mb-6" title={replayed ? 'This sale had already been recorded' : 'Sale recorded'}>
          <span className="inline-flex flex-wrap items-center gap-x-4 gap-y-1">
            <span className="inline-flex items-center gap-1">
              <CheckCircle2 className="size-4" /> Total {formatMoney(justRecorded.totalAmount)}, due {formatDate(justRecorded.dueDate)}.
            </span>
            <span>
              Customer outstanding now {formatMoney(justRecorded.customerOutstanding)}, available credit {formatMoney(justRecorded.customerAvailableCredit)}.
            </span>
          </span>
        </InlineAlert>
      )}

      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle>Items</CardTitle>
            <CardDescription>Names, units and prices as at the time of sale.</CardDescription>
          </CardHeader>
          <div className="border-t">
            <SaleItemsTable items={sale.items} total={sale.totalAmount} />
          </div>
        </Card>

        <div className="space-y-6">
          <Card>
            <CardHeader>
              <CardTitle>Summary</CardTitle>
            </CardHeader>
            <CardContent>
              <DetailList
                columns={1}
                items={[
                  ...(customerBase
                    ? [{ label: 'Customer', value: <CustomerName customerId={sale.customerId} to={`${customerBase}/${sale.customerId}`} /> }]
                    : []),
                  { label: 'Sale date', value: formatDate(sale.saleDate) },
                  { label: 'Due date', value: <span className={sale.isOverdue ? 'font-medium text-destructive' : undefined}>{formatDate(sale.dueDate)}</span> },
                  { label: 'Total', value: <span className="tabular font-semibold">{formatMoney(sale.totalAmount)}</span> },
                  { label: 'Paid', value: <span className="tabular text-emerald-700">{formatMoney(sale.paidAmount)}</span> },
                  { label: 'Outstanding', value: <span className="tabular font-semibold">{formatMoney(sale.outstandingAmount)}</span> },
                ]}
              />
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle>Payments applied</CardTitle>
              <CardDescription>Payments are applied to the oldest unpaid sales first.</CardDescription>
            </CardHeader>
            <CardContent>
              {sale.allocations.length === 0 ? (
                <p className="text-sm text-muted-foreground">No payments applied to this sale yet.</p>
              ) : (
                <ul className="divide-y text-sm">
                  {sale.allocations.map((allocation) => (
                    <li key={allocation.paymentId} className="flex items-center justify-between gap-3 py-2">
                      <span className="flex items-center gap-2">
                        <PaymentMethodBadge method={allocation.method} />
                        <span>
                          {canCorrect ? (
                            <Link to={`${basePath}/payments/${sale.customerId}/${allocation.paymentId}`} className="font-medium text-primary hover:underline">
                              {paymentRef(allocation.paymentId)}
                            </Link>
                          ) : (
                            paymentRef(allocation.paymentId)
                          )}
                          <span className="block text-xs text-muted-foreground">{formatDate(allocation.paymentDate)}</span>
                        </span>
                        {allocation.isReversed && <ReversedBadge />}
                      </span>
                      {allocation.isReversed ? (
                        <span className="tabular text-muted-foreground line-through" title="Reversed: not counted">
                          {formatMoney(allocation.amount)}
                        </span>
                      ) : (
                        <span className="tabular font-medium text-emerald-700">{formatMoney(allocation.amount)}</span>
                      )}
                    </li>
                  ))}
                </ul>
              )}
            </CardContent>
          </Card>
        </div>
      </div>

      {canCorrect && sale.correctionCount > 0 && (
        <Card className="mt-6">
          <CardHeader>
            <CardTitle>Correction history</CardTitle>
            <CardDescription>Every correction with its reason and the items before and after. The original values are never lost.</CardDescription>
          </CardHeader>
          <CardContent>
            {corrections.isPending ? (
              <CardsSkeleton count={1} />
            ) : corrections.isError ? (
              <ErrorState error={corrections.error} onRetry={() => corrections.refetch()} />
            ) : (
              <SaleCorrectionHistory corrections={corrections.data} />
            )}
          </CardContent>
        </Card>
      )}
    </>
  );
}
