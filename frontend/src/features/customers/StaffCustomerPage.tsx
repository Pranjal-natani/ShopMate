import { ShoppingCart } from 'lucide-react';
import { useParams } from 'react-router-dom';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { SaleStatusBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, ErrorState } from '@/components/feedback/States';
import { DataTable } from '@/components/tables/DataTable';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { CreditSummary } from '@/features/customers/components/CreditSummary';
import { useCustomer } from '@/features/customers/hooks';
import { useSales } from '@/features/sales/hooks';
import NotFoundPage from '@/pages/errors/NotFoundPage';
import { ApiError } from '@/utils/errors';
import { formatDate, formatMoney } from '@/utils/format';
import { customerRef, saleRef } from '@/utils/reference';

export default function StaffCustomerPage() {
  const id = Number(useParams().customerId);
  const customerQuery = useCustomer(id);
  const salesQuery = useSales({ customerId: id }, Number.isInteger(id) && id > 0);

  if (!Number.isInteger(id) || id <= 0) return <NotFoundPage />;
  if (customerQuery.isPending) return <CardsSkeleton count={2} />;
  if (customerQuery.isError) {
    if (customerQuery.error instanceof ApiError && customerQuery.error.status === 404) return <NotFoundPage />;
    return <ErrorState error={customerQuery.error} onRetry={() => customerQuery.refetch()} />;
  }
  const customer = customerQuery.data;

  return (
    <>
      <PageHeader
        title={customer.name}
        description={`${customer.phone} · ${customerRef(customer.customerId)}`}
        breadcrumbs={[{ label: 'Dashboard', to: '/staff' }, { label: 'Customers', to: '/staff/customers' }, { label: customer.name }]}
        actions={
          <LinkButton to={`/staff/sales/new?customerId=${customer.customerId}`} disabled={customer.status !== 'ACTIVE'} title={customer.status !== 'ACTIVE' ? 'Only active customers can buy on credit' : undefined}>
            <ShoppingCart /> New sale
          </LinkButton>
        }
      />
      <div className="grid gap-6 lg:grid-cols-3">
        <Card>
          <CardHeader>
            <CardTitle>Credit availability</CardTitle>
            <CardDescription>Checked again by the server for every sale.</CardDescription>
          </CardHeader>
          <CardContent>
            <CreditSummary customer={customer} />
          </CardContent>
        </Card>
        <Card className="lg:col-span-2">
          <CardHeader className="flex-row items-start justify-between gap-2">
            <div>
              <CardTitle>Recorded sales</CardTitle>
              <CardDescription>Newest first (latest 200).</CardDescription>
            </div>
            <LinkButton to={`/staff/sales?customerId=${customer.customerId}&range=all`} variant="ghost" size="sm">
              Open in sales list
            </LinkButton>
          </CardHeader>
          <div className="border-t">
            <DataTable
              rows={salesQuery.data}
              rowKey={(sale) => sale.saleId}
              isLoading={salesQuery.isPending}
              error={salesQuery.error}
              onRetry={() => salesQuery.refetch()}
              emptyTitle="No sales for this customer yet"
              rowHref={(sale) => `/staff/sales/${sale.saleId}`}
              rowLabel={(sale) => `Open ${saleRef(sale.saleId)}`}
              columns={[
                { key: 'id', header: 'Sale', cell: (sale) => <span className="font-medium text-primary">{saleRef(sale.saleId)}</span> },
                { key: 'date', header: 'Sale date', cell: (sale) => formatDate(sale.saleDate) },
                { key: 'due', header: 'Due date', hideOnMobile: true, cell: (sale) => formatDate(sale.dueDate) },
                { key: 'total', header: 'Total', align: 'right', cell: (sale) => formatMoney(sale.totalAmount) },
                { key: 'status', header: 'Payment', cell: (sale) => <SaleStatusBadge status={sale.status} isOverdue={sale.isOverdue} /> },
              ]}
            />
          </div>
        </Card>
      </div>
    </>
  );
}
