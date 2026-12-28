import { Plus } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { DateRangeFilter } from '@/components/common/DateRangeFilter';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { SearchInput } from '@/components/common/SearchInput';
import { PaymentMethodBadge, ReversedBadge } from '@/components/common/StatusBadges';
import { DataTable } from '@/components/tables/DataTable';
import { Card } from '@/components/ui/card';
import { NativeSelect } from '@/components/ui/input';
import { TableCell, TableRow } from '@/components/ui/table';
import { useReportDetails, useUrlDateRange } from '@/features/reports/hooks';
import type { PaymentMethod } from '@/types/api';
import { formatDate, formatMoney } from '@/utils/format';
import { validPaymentsTotal } from '@/utils/payments';
import { paymentRef } from '@/utils/reference';

/** Payments received in a period (from the payment report). Open one to see how it was applied. */
export default function PaymentsPage() {
  const [range, setRange, today] = useUrlDateRange();
  const [search, setSearch] = useState('');
  const [method, setMethod] = useState<'ALL' | PaymentMethod>('ALL');
  const query = useReportDetails(range);

  const rows = useMemo(() => {
    const term = search.trim().toLowerCase();
    return [...(query.data?.payments ?? [])]
      .filter((payment) => (method === 'ALL' || payment.method === method) && (!term || payment.customerName.toLowerCase().includes(term)))
      .sort((a, b) => (a.paymentDate === b.paymentDate ? b.paymentId - a.paymentId : a.paymentDate < b.paymentDate ? 1 : -1));
  }, [query.data, search, method]);
  const filtered = search.trim() !== '' || method !== 'ALL';

  return (
    <>
      <PageHeader
        title="Payments"
        description="Cash and UPI payments received in the selected period."
        breadcrumbs={[{ label: 'Dashboard', to: '/shop' }, { label: 'Payments' }]}
        actions={
          <LinkButton to="/shop/payments/new" variant="success">
            <Plus /> Record payment
          </LinkButton>
        }
      />
      {query.data && (
        <div className="mb-4 grid gap-3 sm:grid-cols-3">
          <Card className="p-4">
            <p className="text-xs text-muted-foreground">Total received</p>
            <p className="tabular mt-1 text-xl font-semibold text-emerald-700">{formatMoney(query.data.paymentsTotal)}</p>
          </Card>
          <Card className="p-4">
            <p className="text-xs text-muted-foreground">Cash</p>
            <p className="tabular mt-1 text-xl font-semibold">{formatMoney(query.data.cashTotal)}</p>
          </Card>
          <Card className="p-4">
            <p className="text-xs text-muted-foreground">UPI</p>
            <p className="tabular mt-1 text-xl font-semibold">{formatMoney(query.data.upiTotal)}</p>
          </Card>
        </div>
      )}
      <Card>
        <div className="space-y-3 border-b p-4">
          <DateRangeFilter value={range} today={today} onChange={setRange} />
          <div className="flex flex-col gap-3 sm:flex-row">
            <SearchInput value={search} onChange={setSearch} placeholder="Filter by customer" label="Filter by customer" />
            <NativeSelect value={method} onChange={(event) => setMethod(event.target.value as 'ALL' | PaymentMethod)} className="sm:w-40" aria-label="Filter by method">
              <option value="ALL">All methods</option>
              <option value="CASH">Cash</option>
              <option value="UPI">UPI</option>
            </NativeSelect>
          </div>
        </div>
        <DataTable
          rows={rows}
          rowKey={(payment) => payment.paymentId}
          isLoading={query.isPending}
          error={query.error}
          onRetry={() => query.refetch()}
          emptyTitle={filtered ? 'No payments match the filters' : 'No payments in this period'}
          rowHref={(payment) => `/shop/payments/${payment.customerId}/${payment.paymentId}`}
          rowLabel={(payment) => `Open ${paymentRef(payment.paymentId)}`}
          columns={[
            { key: 'id', header: 'Payment', cell: (payment) => <span className="font-medium text-primary">{paymentRef(payment.paymentId)}</span> },
            { key: 'date', header: 'Payment date', cell: (payment) => formatDate(payment.paymentDate) },
            {
              key: 'customer',
              header: 'Customer',
              cell: (payment) => (
                <Link to={`/shop/customers/${payment.customerId}`} className="font-medium hover:text-primary hover:underline" onClick={(event) => event.stopPropagation()}>
                  {payment.customerName}
                </Link>
              ),
            },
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
                  <span className="text-muted-foreground line-through" title="Reversed: not counted">
                    {formatMoney(payment.amount)}
                  </span>
                ) : (
                  <span className="font-medium text-emerald-700">{formatMoney(payment.amount)}</span>
                ),
            },
          ]}
          footer={
            rows.length > 0 && (
              <TableRow className="hover:bg-transparent">
                <TableCell colSpan={4} className="text-right">
                  {filtered ? 'Total (filtered)' : 'Total'}
                </TableCell>
                <TableCell className="tabular text-right font-semibold">{formatMoney(filtered ? validPaymentsTotal(rows) : (query.data?.paymentsTotal ?? 0))}</TableCell>
              </TableRow>
            )
          }
        />
      </Card>
    </>
  );
}
