import { AlertTriangle, CalendarClock, Users, Wallet } from 'lucide-react';
import { Link } from 'react-router-dom';
import { KpiCard } from '@/components/common/KpiCard';
import { PageHeader } from '@/components/common/PageHeader';
import { CustomerStatusBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, ErrorState } from '@/components/feedback/States';
import { DataTable } from '@/components/tables/DataTable';
import { Card, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useReportDetails } from '@/features/reports/hooks';
import { cn } from '@/lib/utils';
import { formatCount, formatDate, formatMoney } from '@/utils/format';
import { saleRef } from '@/utils/reference';

export default function DuesOverviewPage() {
  // Outstanding and overdue reports are current values; the date range only affects sales and payments.
  const query = useReportDetails({});

  return (
    <>
      <PageHeader
        title="Dues"
        description="Overdue sales and customers with balances, as of today. Open a customer for their sale-wise due dates, including upcoming ones."
        breadcrumbs={[{ label: 'Dashboard', to: '/shop' }, { label: 'Dues' }]}
      />
      {query.isPending ? (
        <CardsSkeleton />
      ) : query.isError ? (
        <ErrorState error={query.error} onRetry={() => query.refetch()} />
      ) : (
        <>
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <KpiCard label="Total outstanding" value={formatMoney(query.data.summary.totalOutstanding)} icon={Wallet} tone="amber" />
            <KpiCard label="Overdue amount" value={formatMoney(query.data.summary.overdueOutstanding)} icon={AlertTriangle} tone="red" valueClassName={query.data.summary.overdueOutstanding > 0 ? 'text-destructive' : undefined} />
            <KpiCard label="Overdue sales" value={formatCount(query.data.summary.overdueSalesCount)} icon={CalendarClock} tone="red" />
            <KpiCard label="Customers with overdue" value={formatCount(query.data.summary.customersWithOverdue)} icon={Users} tone="slate" />
          </div>

          <Card className="mt-6">
            <CardHeader>
              <CardTitle className="text-destructive">Overdue sales</CardTitle>
              <CardDescription>Not fully paid and past the due date, as of {formatDate(query.data.summary.asOf)}.</CardDescription>
            </CardHeader>
            <div className="border-t">
              <DataTable
                rows={query.data.overdue}
                rowKey={(row) => row.saleId}
                emptyTitle="No overdue sales"
                emptyDescription="Every unpaid sale is still within its due date."
                rowHref={(row) => `/shop/sales/${row.saleId}`}
                rowLabel={(row) => `Open ${saleRef(row.saleId)}`}
                columns={[
                  { key: 'sale', header: 'Sale', cell: (row) => <span className="font-medium text-primary">{saleRef(row.saleId)}</span> },
                  {
                    key: 'customer',
                    header: 'Customer',
                    cell: (row) => (
                      <div>
                        <Link to={`/shop/customers/${row.customerId}`} className="font-medium hover:text-primary hover:underline" onClick={(event) => event.stopPropagation()}>
                          {row.customerName}
                        </Link>
                        <p className="text-xs text-muted-foreground">{row.phone}</p>
                      </div>
                    ),
                  },
                  { key: 'due', header: 'Due date', cell: (row) => <span className="font-medium text-destructive">{formatDate(row.dueDate)}</span> },
                  { key: 'days', header: 'Days overdue', align: 'right', cell: (row) => row.daysOverdue },
                  { key: 'total', header: 'Total', align: 'right', hideOnMobile: true, cell: (row) => formatMoney(row.totalAmount) },
                  { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (row) => <span className="font-semibold text-destructive">{formatMoney(row.outstandingAmount)}</span> },
                ]}
              />
            </div>
          </Card>

          <Card className="mt-6">
            <CardHeader>
              <CardTitle>Customers with outstanding balances</CardTitle>
              <CardDescription>Open a customer to see each sale's due date.</CardDescription>
            </CardHeader>
            <div className="border-t">
              <DataTable
                rows={query.data.outstanding}
                rowKey={(row) => row.customerId}
                emptyTitle="No outstanding balances"
                rowHref={(row) => `/shop/customers/${row.customerId}`}
                rowLabel={(row) => `Open ${row.customerName}`}
                columns={[
                  {
                    key: 'customer',
                    header: 'Customer',
                    cell: (row) => (
                      <div>
                        <p className="font-medium">{row.customerName}</p>
                        <p className="text-xs text-muted-foreground">{row.phone}</p>
                      </div>
                    ),
                  },
                  { key: 'status', header: 'Status', hideOnMobile: true, cell: (row) => <CustomerStatusBadge status={row.status} /> },
                  { key: 'limit', header: 'Credit limit', align: 'right', hideOnMobile: true, cell: (row) => formatMoney(row.creditLimit) },
                  { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (row) => <span className="font-medium">{formatMoney(row.outstanding)}</span> },
                  { key: 'overdue', header: 'Overdue', align: 'right', cell: (row) => <span className={cn(row.overdueAmount > 0 && 'font-medium text-destructive')}>{formatMoney(row.overdueAmount)}</span> },
                ]}
              />
            </div>
          </Card>
        </>
      )}
    </>
  );
}
