import { ArrowRight, ShoppingCart } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { SaleStatusBadge } from '@/components/common/StatusBadges';
import { DataTable } from '@/components/tables/DataTable';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useAuth } from '@/contexts/auth-context';
import { CreditSummary } from '@/features/customers/components/CreditSummary';
import { CustomerName } from '@/features/customers/components/CustomerName';
import { CustomerPicker } from '@/features/customers/components/CustomerPicker';
import { useSales } from '@/features/sales/hooks';
import { useShop, useShopToday } from '@/hooks/useShop';
import type { CustomerResponse } from '@/types/api';
import { formatDate, formatMoney } from '@/utils/format';
import { saleRef } from '@/utils/reference';

export default function StaffDashboardPage() {
  const { user } = useAuth();
  const { data: shop } = useShop();
  const { today } = useShopToday();
  const [customer, setCustomer] = useState<CustomerResponse | null>(null);
  const todaysSales = useSales({ from: today, to: today });

  return (
    <>
      <PageHeader
        title={`Hello${user ? `, ${user.fullName.split(' ')[0]}` : ''}`}
        description={shop?.name}
        actions={
          <LinkButton to="/staff/sales/new">
            <ShoppingCart /> New sale
          </LinkButton>
        }
      />

      <div className="grid items-start gap-6 lg:grid-cols-5">
        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle>Check customer credit</CardTitle>
            <CardDescription>Find a customer to see how much credit is available.</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <CustomerPicker selected={customer} onSelect={setCustomer} onClear={() => setCustomer(null)} />
            {customer && (
              <>
                <CreditSummary customer={customer} />
                <div className="flex flex-wrap gap-2">
                  <LinkButton to={`/staff/sales/new?customerId=${customer.customerId}`} disabled={customer.status !== 'ACTIVE'} size="sm">
                    <ShoppingCart /> Start a sale
                  </LinkButton>
                  <LinkButton to={`/staff/customers/${customer.customerId}`} variant="outline" size="sm">
                    Customer details
                  </LinkButton>
                </div>
              </>
            )}
          </CardContent>
        </Card>

        <Card className="lg:col-span-3">
          <CardHeader className="flex-row items-center justify-between gap-2">
            <div>
              <CardTitle>Today's sales</CardTitle>
              <CardDescription>{formatDate(today)}</CardDescription>
            </div>
            <Link to="/staff/sales" className="inline-flex items-center gap-1 text-sm font-medium text-primary hover:underline">
              All sales <ArrowRight className="size-3.5" />
            </Link>
          </CardHeader>
          <div className="border-t">
            <DataTable
              rows={todaysSales.data}
              rowKey={(sale) => sale.saleId}
              isLoading={todaysSales.isPending}
              error={todaysSales.error}
              onRetry={() => todaysSales.refetch()}
              emptyTitle="No sales recorded today"
              rowHref={(sale) => `/staff/sales/${sale.saleId}`}
              rowLabel={(sale) => `Open ${saleRef(sale.saleId)}`}
              columns={[
                { key: 'id', header: 'Sale', cell: (sale) => <span className="font-medium text-primary">{saleRef(sale.saleId)}</span> },
                { key: 'customer', header: 'Customer', cell: (sale) => <CustomerName customerId={sale.customerId} /> },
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
