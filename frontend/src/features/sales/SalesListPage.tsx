import { CalendarRange, Plus, UserSearch, X } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { DateRangeFilter, type DateRangeValue } from '@/components/common/DateRangeFilter';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { CorrectedBadge, SaleStatusBadge } from '@/components/common/StatusBadges';
import { DataTable } from '@/components/tables/DataTable';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { NativeSelect } from '@/components/ui/input';
import { CustomerName } from '@/features/customers/components/CustomerName';
import { CustomerPicker } from '@/features/customers/components/CustomerPicker';
import { useCustomer } from '@/features/customers/hooks';
import { useSales } from '@/features/sales/hooks';
import { useShopToday } from '@/hooks/useShop';
import type { SaleSummaryResponse } from '@/types/api';
import { isIsoDate, monthStart } from '@/utils/dates';
import { formatDate, formatMoney } from '@/utils/format';
import { customerRef, saleRef } from '@/utils/reference';

type StatusFilter = 'all' | 'open' | 'overdue' | 'paid';

const STATUS_FILTERS: { value: StatusFilter; label: string }[] = [
  { value: 'all', label: 'All sales' },
  { value: 'open', label: 'Payment pending' },
  { value: 'overdue', label: 'Overdue' },
  { value: 'paid', label: 'Paid in full' },
];

function matches(sale: SaleSummaryResponse, filter: StatusFilter): boolean {
  if (filter === 'open') return sale.status !== 'PAID';
  if (filter === 'overdue') return sale.isOverdue;
  if (filter === 'paid') return sale.status === 'PAID';
  return true;
}

/** Recorded credit sales (newest first, up to 200 per query) for a date range and optionally one customer. */
export default function SalesListPage({ basePath, customerBase }: { basePath: string; customerBase: string }) {
  const [params, setParams] = useSearchParams();
  const { today } = useShopToday();
  const from = isIsoDate(params.get('from') ?? '') ? (params.get('from') as string) : monthStart(today);
  const to = isIsoDate(params.get('to') ?? '') ? (params.get('to') as string) : today;
  const customerId = Number(params.get('customerId')) || undefined;
  const allDates = params.get('range') === 'all';
  const status = (STATUS_FILTERS.find((item) => item.value === params.get('status'))?.value ?? 'all') as StatusFilter;
  const query = useSales(allDates ? { customerId } : { from, to, customerId });
  const customerQuery = useCustomer(customerId);
  const [pickingCustomer, setPickingCustomer] = useState(false);

  const rows = useMemo(() => (query.data ?? []).filter((sale) => matches(sale, status)), [query.data, status]);

  const update = (changes: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params);
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    setParams(next, { replace: true });
  };

  return (
    <>
      <PageHeader
        title="Sales"
        description={allDates ? 'All recorded sales (latest 200).' : 'Sales recorded in the selected period.'}
        breadcrumbs={[{ label: 'Dashboard', to: basePath }, { label: 'Sales' }]}
        actions={
          <LinkButton to={`${basePath}/sales/new`}>
            <Plus /> New sale
          </LinkButton>
        }
      />
      <Card>
        <div className="space-y-3 border-b p-4">
          {allDates ? (
            <div className="flex flex-wrap items-center gap-3 text-sm">
              <span className="inline-flex items-center gap-2 font-medium">
                <CalendarRange className="size-4 text-muted-foreground" aria-hidden /> All dates
              </span>
              <Button variant="outline" size="sm" onClick={() => update({ range: undefined })}>
                Choose dates
              </Button>
            </div>
          ) : (
            <div className="flex flex-col gap-3 lg:flex-row lg:items-end">
              <DateRangeFilter value={{ from, to }} today={today} onChange={(range: DateRangeValue) => update({ from: range.from, to: range.to, range: undefined })} />
              <Button variant="outline" size="sm" className="h-9 self-start lg:self-auto" onClick={() => update({ range: 'all', from: undefined, to: undefined })}>
                All dates
              </Button>
            </div>
          )}
          <div className="flex flex-wrap items-center gap-3">
            <NativeSelect value={status} onChange={(event) => update({ status: event.target.value === 'all' ? undefined : event.target.value })} className="w-48" aria-label="Show sales">
              {STATUS_FILTERS.map((item) => (
                <option key={item.value} value={item.value}>
                  {item.label}
                </option>
              ))}
            </NativeSelect>
            {customerId ? (
              <span className="inline-flex items-center gap-1 rounded-full bg-primary/10 py-1 pr-1 pl-3 text-sm text-primary">
                Customer: {customerQuery.data?.name ?? customerRef(customerId)}
                <Button variant="ghost" size="icon" className="size-6 rounded-full" onClick={() => update({ customerId: undefined })} aria-label="Clear customer filter">
                  <X className="size-3.5" />
                </Button>
              </span>
            ) : (
              <Button variant="outline" size="sm" className="h-9" onClick={() => setPickingCustomer(true)}>
                <UserSearch /> Filter by customer
              </Button>
            )}
            {query.data && (
              <p className="ml-auto text-sm text-muted-foreground">
                {rows.length} sale{rows.length === 1 ? '' : 's'}
                {query.data.length >= 200 && ' (latest 200; choose dates to see older ones)'}
              </p>
            )}
          </div>
        </div>
        <DataTable
          rows={rows}
          rowKey={(sale) => sale.saleId}
          isLoading={query.isPending}
          error={query.error}
          onRetry={() => query.refetch()}
          emptyTitle="No sales in this period"
          emptyDescription="Change the dates or record a new sale."
          rowHref={(sale) => `${basePath}/sales/${sale.saleId}`}
          rowLabel={(sale) => `Open ${saleRef(sale.saleId)}`}
          columns={[
            { key: 'id', header: 'Sale', cell: (sale) => <span className="font-medium text-primary">{saleRef(sale.saleId)}</span> },
            { key: 'customer', header: 'Customer', cell: (sale) => <CustomerName customerId={sale.customerId} to={`${customerBase}/${sale.customerId}`} /> },
            { key: 'date', header: 'Sale date', cell: (sale) => formatDate(sale.saleDate) },
            { key: 'due', header: 'Due date', hideOnMobile: true, cell: (sale) => <span className={sale.isOverdue ? 'font-medium text-destructive' : undefined}>{formatDate(sale.dueDate)}</span> },
            { key: 'total', header: 'Total', align: 'right', cell: (sale) => formatMoney(sale.totalAmount) },
            { key: 'paid', header: 'Paid', align: 'right', hideOnMobile: true, cell: (sale) => formatMoney(sale.paidAmount) },
            { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (sale) => <span className="font-medium">{formatMoney(sale.outstandingAmount)}</span> },
            {
              key: 'status',
              header: 'Payment',
              cell: (sale) => (
                <span className="inline-flex flex-wrap items-center gap-1.5">
                  <SaleStatusBadge status={sale.status} isOverdue={sale.isOverdue} />
                  <CorrectedBadge count={sale.correctionCount} />
                </span>
              ),
            },
          ]}
        />
      </Card>

      <Dialog open={pickingCustomer} onOpenChange={setPickingCustomer}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Filter sales by customer</DialogTitle>
            <DialogDescription>Search by name or phone number.</DialogDescription>
          </DialogHeader>
          <CustomerPicker
            selected={null}
            autoFocus
            onSelect={(customer) => {
              setPickingCustomer(false);
              update({ customerId: String(customer.customerId) });
            }}
            onClear={() => undefined}
          />
        </DialogContent>
      </Dialog>
    </>
  );
}
