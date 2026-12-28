import { AlertTriangle, ArrowRight, BadgeIndianRupee, ReceiptText, ShoppingCart, Wallet } from 'lucide-react';
import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import { MoneyBarChart } from '@/components/charts/Charts';
import { KpiCard } from '@/components/common/KpiCard';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { PeriodSelect } from '@/components/common/PeriodSelect';
import { PaymentAmount } from '@/components/common/PaymentAmount';
import { PaymentMethodBadge, SaleStatusBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, EmptyState, ErrorState } from '@/components/feedback/States';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useAuth } from '@/contexts/auth-context';
import { useReportDetails, useUrlDateRange } from '@/features/reports/hooks';
import { useShop } from '@/hooks/useShop';
import type { ReportBundle } from '@/types/api';
import { formatDate, formatMoney, pluralize } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

function salesByDay(data: ReportBundle) {
  const byDay = new Map<string, number>();
  for (const sale of data.sales) byDay.set(sale.saleDate, (byDay.get(sale.saleDate) ?? 0) + sale.totalAmount);
  return [...byDay.entries()]
    .sort(([a], [b]) => (a < b ? -1 : 1))
    .map(([day, value]) => ({ label: formatDate(day).slice(0, 6), value: Math.round(value * 100) / 100 }));
}

function ListLink({ to, children }: { to: string; children: string }) {
  return (
    <Link to={to} className="inline-flex shrink-0 items-center gap-1 text-sm font-medium whitespace-nowrap text-primary hover:underline">
      {children} <ArrowRight className="size-3.5" />
    </Link>
  );
}

export default function ShopkeeperDashboardPage() {
  const { user } = useAuth();
  const { data: shop } = useShop();
  const [range, setRange, today] = useUrlDateRange();
  const report = useReportDetails(range);
  const data = report.data;

  const dailySales = useMemo(() => (data ? salesByDay(data) : []), [data]);
  const recentSales = useMemo(() => (data ? [...data.sales].sort((a, b) => b.saleId - a.saleId).slice(0, 5) : []), [data]);
  const recentPayments = useMemo(() => (data ? [...data.payments].sort((a, b) => b.paymentId - a.paymentId).slice(0, 5) : []), [data]);
  const overdueCustomers = useMemo(
    () => (data ? data.outstanding.filter((row) => row.overdueAmount > 0).sort((a, b) => b.overdueAmount - a.overdueAmount).slice(0, 5) : []),
    [data],
  );

  return (
    <>
      <PageHeader
        title={`Welcome back, ${user?.fullName.split(' ')[0] ?? ''}`.trim()}
        description={shop?.name}
        actions={
          <>
            <LinkButton to="/shop/payments/new" variant="outline">
              <BadgeIndianRupee /> Record payment
            </LinkButton>
            <LinkButton to="/shop/sales/new">
              <ShoppingCart /> New sale
            </LinkButton>
          </>
        }
      />

      {report.isPending ? (
        <CardsSkeleton />
      ) : report.isError ? (
        <ErrorState error={report.error} onRetry={() => report.refetch()} />
      ) : (
        data && (
          <div className="space-y-6">
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              <KpiCard label="Outstanding" value={formatMoney(data.summary.totalOutstanding)} hint={`${pluralize(data.outstanding.length, 'customer')} ${data.outstanding.length === 1 ? 'owes' : 'owe'} money`} icon={Wallet} tone="amber" />
              <KpiCard
                label="Overdue"
                value={formatMoney(data.summary.overdueOutstanding)}
                hint={`${pluralize(data.summary.overdueSalesCount, 'sale')}, ${pluralize(data.summary.customersWithOverdue, 'customer')}`}
                icon={AlertTriangle}
                tone="red"
                valueClassName={data.summary.overdueOutstanding > 0 ? 'text-destructive' : undefined}
              />
              <KpiCard label="Sales" value={formatMoney(data.summary.totalSales)} hint={`${pluralize(data.summary.salesCount, 'sale')} in the period`} icon={ReceiptText} tone="blue" />
              <KpiCard
                label="Payments received"
                value={formatMoney(data.summary.paymentsReceived)}
                hint={`Cash ${formatMoney(data.summary.cashReceived)}, UPI ${formatMoney(data.summary.upiReceived)}`}
                icon={BadgeIndianRupee}
                tone="green"
              />
            </div>

            <div className="grid gap-6 xl:grid-cols-3">
              <Card className="xl:col-span-2">
                <CardHeader className="flex-row items-start justify-between gap-3">
                  <div>
                    <CardTitle>Sales by day</CardTitle>
                    <CardDescription>Credit sales recorded in the selected period.</CardDescription>
                  </div>
                  <PeriodSelect value={range} today={today} onChange={setRange} />
                </CardHeader>
                <CardContent>
                  <MoneyBarChart data={dailySales} emptyText="No sales in this period" />
                </CardContent>
              </Card>

              <Card>
                <CardHeader className="flex-row items-center justify-between gap-2">
                  <div>
                    <CardTitle>Overdue customers</CardTitle>
                    <CardDescription>Customers who have passed a due date.</CardDescription>
                  </div>
                  <ListLink to="/shop/dues">View all</ListLink>
                </CardHeader>
                <CardContent className="px-0">
                  {overdueCustomers.length === 0 ? (
                    <EmptyState title="No overdue payments" description="All customers are within their due dates." className="py-8" />
                  ) : (
                    <ul className="divide-y">
                      {overdueCustomers.map((row) => (
                        <li key={row.customerId}>
                          <Link to={`/shop/customers/${row.customerId}`} className="flex items-center justify-between gap-3 px-5 py-3 hover:bg-muted/40">
                            <span className="min-w-0">
                              <span className="block truncate text-sm font-medium">{row.customerName}</span>
                              <span className="block text-xs text-muted-foreground">{row.phone}</span>
                            </span>
                            <span className="tabular text-sm font-semibold text-destructive">{formatMoney(row.overdueAmount)}</span>
                          </Link>
                        </li>
                      ))}
                    </ul>
                  )}
                </CardContent>
              </Card>
            </div>

            <div className="grid gap-6 lg:grid-cols-2">
              <Card>
                <CardHeader className="flex-row items-center justify-between gap-2">
                  <CardTitle>Recent sales</CardTitle>
                  <ListLink to="/shop/sales">View all</ListLink>
                </CardHeader>
                <CardContent className="px-0">
                  {recentSales.length === 0 ? (
                    <EmptyState title="No sales in this period" className="py-8" />
                  ) : (
                    <ul className="divide-y">
                      {recentSales.map((sale) => (
                        <li key={sale.saleId}>
                          <Link to={`/shop/sales/${sale.saleId}`} className="flex items-center justify-between gap-3 px-5 py-3 hover:bg-muted/40">
                            <span className="min-w-0">
                              <span className="block truncate text-sm font-medium">{sale.customerName}</span>
                              <span className="block text-xs text-muted-foreground">
                                {saleRef(sale.saleId)} · {formatDate(sale.saleDate)}
                              </span>
                            </span>
                            <span className="flex flex-col items-end gap-1">
                              <span className="tabular text-sm font-medium">{formatMoney(sale.totalAmount)}</span>
                              <SaleStatusBadge status={sale.status} />
                            </span>
                          </Link>
                        </li>
                      ))}
                    </ul>
                  )}
                </CardContent>
              </Card>

              <Card>
                <CardHeader className="flex-row items-center justify-between gap-2">
                  <CardTitle>Recent payments</CardTitle>
                  <ListLink to="/shop/payments">View all</ListLink>
                </CardHeader>
                <CardContent className="px-0">
                  {recentPayments.length === 0 ? (
                    <EmptyState title="No payments in this period" className="py-8" />
                  ) : (
                    <ul className="divide-y">
                      {recentPayments.map((payment) => (
                        <li key={payment.paymentId}>
                          <Link to={`/shop/payments/${payment.customerId}/${payment.paymentId}`} className="flex items-center justify-between gap-3 px-5 py-3 hover:bg-muted/40">
                            <span className="min-w-0">
                              <span className="block truncate text-sm font-medium">{payment.customerName}</span>
                              <span className="block text-xs text-muted-foreground">
                                {paymentRef(payment.paymentId)} · {formatDate(payment.paymentDate)}
                              </span>
                            </span>
                            <span className="flex flex-col items-end gap-1">
                              <PaymentAmount amount={payment.amount} isReversed={payment.isReversed} className="text-sm" />
                              <PaymentMethodBadge method={payment.method} />
                            </span>
                          </Link>
                        </li>
                      ))}
                    </ul>
                  )}
                </CardContent>
              </Card>
            </div>
          </div>
        )
      )}
    </>
  );
}
