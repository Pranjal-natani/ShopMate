import { AlertTriangle, BadgeIndianRupee, ReceiptText, Wallet } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { DateRangeFilter } from '@/components/common/DateRangeFilter';
import { KpiCard } from '@/components/common/KpiCard';
import { PageHeader } from '@/components/common/PageHeader';
import { PaymentAmount } from '@/components/common/PaymentAmount';
import { CustomerStatusBadge, PaymentMethodBadge, SaleStatusBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, ErrorState } from '@/components/feedback/States';
import { DataTable } from '@/components/tables/DataTable';
import { Card } from '@/components/ui/card';
import { TableCell, TableRow } from '@/components/ui/table';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { ExportButtons } from '@/features/reports/ExportButtons';
import { useReportDetails, useUrlDateRange } from '@/features/reports/hooks';
import type { ReportKind } from '@/types/api';
import { formatCount, formatDate, formatDateTime, formatMoney } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

function TotalRow({ label, span, values }: { label: string; span: number; values: (string | null)[] }) {
  return (
    <TableRow className="hover:bg-transparent">
      <TableCell colSpan={span} className="text-right">
        {label}
      </TableCell>
      {values.map((value, index) => (
        <TableCell key={index} className="tabular text-right font-semibold">
          {value}
        </TableCell>
      ))}
    </TableRow>
  );
}

const customerLink = (id: number, name: string) => (
  <Link to={`/shop/customers/${id}`} className="font-medium hover:text-primary hover:underline">
    {name}
  </Link>
);

export default function ReportsPage() {
  const [range, setRange, today] = useUrlDateRange();
  const [tab, setTab] = useState<Exclude<ReportKind, 'all'>>('sales');
  const query = useReportDetails(range);
  const data = query.data;

  return (
    <>
      <PageHeader
        title="Reports"
        description="Sales and payments for the selected period; outstanding and overdue balances as of today."
        breadcrumbs={[{ label: 'Dashboard', to: '/shop' }, { label: 'Reports' }]}
        actions={<ExportButtons report="all" range={range} />}
      />
      <Card className="mb-6 p-4">
        <DateRangeFilter value={range} today={today} onChange={setRange} />
      </Card>

      {query.isPending ? (
        <CardsSkeleton />
      ) : query.isError ? (
        <ErrorState error={query.error} onRetry={() => query.refetch()} />
      ) : (
        data && (
          <>
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              <KpiCard label="Sales" value={formatMoney(data.summary.totalSales)} hint={`${formatCount(data.summary.salesCount)} sales`} icon={ReceiptText} tone="blue" />
              <KpiCard
                label="Payments received"
                value={formatMoney(data.summary.paymentsReceived)}
                hint={`Cash ${formatMoney(data.summary.cashReceived)} · UPI ${formatMoney(data.summary.upiReceived)}`}
                icon={BadgeIndianRupee}
                tone="green"
              />
              <KpiCard label="Total outstanding" value={formatMoney(data.summary.totalOutstanding)} hint={`As of ${formatDate(data.summary.asOf)}`} icon={Wallet} tone="amber" />
              <KpiCard
                label="Overdue"
                value={formatMoney(data.summary.overdueOutstanding)}
                hint={`${formatCount(data.summary.overdueSalesCount)} sales · ${formatCount(data.summary.customersWithOverdue)} customers`}
                icon={AlertTriangle}
                tone="red"
              />
            </div>

            <Tabs value={tab} onValueChange={(value) => setTab(value as typeof tab)} className="mt-6">
              <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                <TabsList>
                  <TabsTrigger value="sales">Sales ({data.sales.length})</TabsTrigger>
                  <TabsTrigger value="payments">Payments ({data.payments.length})</TabsTrigger>
                  <TabsTrigger value="outstanding">Outstanding ({data.outstanding.length})</TabsTrigger>
                  <TabsTrigger value="overdue">Overdue ({data.overdue.length})</TabsTrigger>
                </TabsList>
                <ExportButtons report={tab} range={range} />
              </div>

              <TabsContent value="sales">
                <Card>
                  <DataTable
                    rows={data.sales}
                    rowKey={(row) => row.saleId}
                    emptyTitle="No sales in this period"
                    columns={[
                      { key: 'id', header: 'Sale', cell: (row) => <Link to={`/shop/sales/${row.saleId}`} className="font-medium text-primary hover:underline">{saleRef(row.saleId)}</Link> },
                      { key: 'date', header: 'Sale date', cell: (row) => formatDate(row.saleDate) },
                      { key: 'due', header: 'Due date', hideOnMobile: true, cell: (row) => formatDate(row.dueDate) },
                      { key: 'customer', header: 'Customer', cell: (row) => customerLink(row.customerId, row.customerName) },
                      { key: 'status', header: 'Status', cell: (row) => <SaleStatusBadge status={row.status} /> },
                      { key: 'total', header: 'Total', align: 'right', cell: (row) => formatMoney(row.totalAmount) },
                      { key: 'paid', header: 'Paid', align: 'right', cell: (row) => formatMoney(row.paidAmount) },
                      { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (row) => formatMoney(row.outstandingAmount) },
                    ]}
                    footer={<TotalRow label="Totals" span={5} values={[formatMoney(data.salesTotal), formatMoney(data.salesPaidTotal), formatMoney(data.salesOutstandingTotal)]} />}
                  />
                </Card>
              </TabsContent>

              <TabsContent value="payments">
                <Card>
                  <DataTable
                    rows={data.payments}
                    rowKey={(row) => row.paymentId}
                    emptyTitle="No payments in this period"
                    columns={[
                      { key: 'id', header: 'Payment', cell: (row) => <Link to={`/shop/payments/${row.customerId}/${row.paymentId}`} className="font-medium text-primary hover:underline">{paymentRef(row.paymentId)}</Link> },
                      { key: 'date', header: 'Payment date', cell: (row) => formatDate(row.paymentDate) },
                      { key: 'customer', header: 'Customer', cell: (row) => customerLink(row.customerId, row.customerName) },
                      { key: 'method', header: 'Method', cell: (row) => <PaymentMethodBadge method={row.method} /> },
                      { key: 'amount', header: 'Amount', align: 'right', cell: (row) => <PaymentAmount amount={row.amount} isReversed={row.isReversed} className="font-normal text-foreground" /> },
                    ]}
                    footer={
                      <>
                        <TotalRow label="Cash" span={4} values={[formatMoney(data.cashTotal)]} />
                        <TotalRow label="UPI" span={4} values={[formatMoney(data.upiTotal)]} />
                        <TotalRow label="Total received" span={4} values={[formatMoney(data.paymentsTotal)]} />
                      </>
                    }
                  />
                </Card>
              </TabsContent>

              <TabsContent value="outstanding">
                <Card>
                  <DataTable
                    rows={data.outstanding}
                    rowKey={(row) => row.customerId}
                    emptyTitle="No outstanding balances"
                    columns={[
                      { key: 'customer', header: 'Customer', cell: (row) => customerLink(row.customerId, row.customerName) },
                      { key: 'phone', header: 'Phone', hideOnMobile: true, cell: (row) => row.phone },
                      { key: 'status', header: 'Status', cell: (row) => <CustomerStatusBadge status={row.status} /> },
                      { key: 'limit', header: 'Credit limit', align: 'right', cell: (row) => formatMoney(row.creditLimit) },
                      { key: 'available', header: 'Available', align: 'right', cell: (row) => formatMoney(row.availableCredit) },
                      { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (row) => formatMoney(row.outstanding) },
                      { key: 'overdue', header: 'Overdue', align: 'right', cell: (row) => formatMoney(row.overdueAmount) },
                    ]}
                    footer={<TotalRow label="Totals" span={5} values={[formatMoney(data.outstandingTotal), formatMoney(data.outstandingOverdueTotal)]} />}
                  />
                </Card>
              </TabsContent>

              <TabsContent value="overdue">
                <Card>
                  <DataTable
                    rows={data.overdue}
                    rowKey={(row) => row.saleId}
                    emptyTitle="No overdue sales"
                    columns={[
                      { key: 'id', header: 'Sale', cell: (row) => <Link to={`/shop/sales/${row.saleId}`} className="font-medium text-primary hover:underline">{saleRef(row.saleId)}</Link> },
                      { key: 'customer', header: 'Customer', cell: (row) => customerLink(row.customerId, row.customerName) },
                      { key: 'saleDate', header: 'Sale date', hideOnMobile: true, cell: (row) => formatDate(row.saleDate) },
                      { key: 'due', header: 'Due date', cell: (row) => <span className="text-destructive">{formatDate(row.dueDate)}</span> },
                      { key: 'days', header: 'Days overdue', align: 'right', cell: (row) => row.daysOverdue },
                      { key: 'total', header: 'Total', align: 'right', hideOnMobile: true, cell: (row) => formatMoney(row.totalAmount) },
                      { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (row) => formatMoney(row.outstandingAmount) },
                    ]}
                    footer={<TotalRow label="Total overdue" span={6} values={[formatMoney(data.overdueTotal)]} />}
                  />
                </Card>
              </TabsContent>
            </Tabs>
            <p className="mt-4 text-xs text-muted-foreground">
              {data.shopName ?? 'ShopMate'} · Generated {formatDateTime(data.generatedAtUtc)} · Dates in {data.timeZoneId}
            </p>
          </>
        )
      )}
    </>
  );
}
