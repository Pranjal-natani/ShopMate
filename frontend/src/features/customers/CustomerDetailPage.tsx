import { AlertTriangle, BadgeIndianRupee, Ban, CircleCheck, CreditCard, KeyRound, MoreHorizontal, Pencil, ReceiptText, ShoppingCart, UserX, Wallet } from 'lucide-react';
import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { toast } from 'sonner';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { LinkButton } from '@/components/common/LinkButton';
import { DetailList } from '@/components/common/DetailList';
import { KpiCard } from '@/components/common/KpiCard';
import { PageHeader } from '@/components/common/PageHeader';
import { CustomerStatusBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, ErrorState, TableSkeleton } from '@/components/feedback/States';
import { ResetPasswordDialog } from '@/components/forms/ResetPasswordDialog';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuTrigger } from '@/components/ui/dropdown-menu';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { CreditLimitHistoryTable } from '@/features/credit-limits/CreditLimitHistoryTable';
import { CreditSummary } from '@/features/customers/components/CreditSummary';
import { CreditLimitDialog, EditCustomerDialog } from '@/features/customers/components/CustomerDialogs';
import { useCustomer, useDues, useLedger, useResetCustomerPassword, useSetCustomerStatus } from '@/features/customers/hooks';
import { DuesTable } from '@/features/ledger/DuesTable';
import { PaymentsHistoryTable } from '@/features/ledger/PaymentsHistoryTable';
import { PurchasesTable } from '@/features/ledger/PurchasesTable';
import { TransactionHistory } from '@/features/ledger/TransactionHistory';
import NotFoundPage from '@/pages/errors/NotFoundPage';
import type { CustomerStatus } from '@/types/api';
import { ApiError, errorMessage } from '@/utils/errors';
import { formatDate, formatDateTime, formatMoney, formatTimestampDate } from '@/utils/format';
import { customerRef } from '@/utils/reference';

const STATUS_ACTIONS: Record<CustomerStatus, { title: string; description: string; confirm: string; success: string; destructive: boolean }> = {
  ACTIVE: { title: 'Unblock customer?', description: 'The customer can buy on credit again, up to the available credit.', confirm: 'Unblock', success: 'Customer unblocked', destructive: false },
  BLOCKED: { title: 'Block customer?', description: 'New credit sales are refused until the customer is unblocked. Payments can still be recorded and the customer can still log in.', confirm: 'Block customer', success: 'Customer blocked', destructive: true },
  INACTIVE: { title: 'Mark customer inactive?', description: 'New credit sales are refused. Use this for customers who no longer buy from the shop. Their history is kept.', confirm: 'Mark inactive', success: 'Customer marked inactive', destructive: true },
};

export default function CustomerDetailPage() {
  const id = Number(useParams().customerId);
  const customerQuery = useCustomer(id);
  const ledgerQuery = useLedger(id);
  const duesQuery = useDues(id);
  const setStatus = useSetCustomerStatus(id);
  const resetPassword = useResetCustomerPassword(id);
  const [dialog, setDialog] = useState<'edit' | 'limit' | 'password' | null>(null);
  const [statusTarget, setStatusTarget] = useState<CustomerStatus | null>(null);

  if (!Number.isInteger(id) || id <= 0) return <NotFoundPage />;
  if (customerQuery.isPending) return <CardsSkeleton />;
  if (customerQuery.isError) {
    if (customerQuery.error instanceof ApiError && customerQuery.error.status === 404) return <NotFoundPage />;
    return <ErrorState error={customerQuery.error} onRetry={() => customerQuery.refetch()} />;
  }
  const customer = customerQuery.data;
  const saleLink = (saleId: number) => `/shop/sales/${saleId}`;

  const changeStatus = async () => {
    if (!statusTarget) return;
    try {
      await setStatus.mutateAsync(statusTarget);
      toast.success(STATUS_ACTIONS[statusTarget].success);
      setStatusTarget(null);
    } catch (error) {
      toast.error(errorMessage(error));
    }
  };

  return (
    <>
      <PageHeader
        title={customer.name}
        description={
          <span className="inline-flex flex-wrap items-center gap-2">
            <CustomerStatusBadge status={customer.status} />
            <span>
              {customer.phone} · {customerRef(customer.customerId)} · customer since {formatTimestampDate(customer.createdAt)}
            </span>
          </span>
        }
        breadcrumbs={[{ label: 'Dashboard', to: '/shop' }, { label: 'Customers', to: '/shop/customers' }, { label: customer.name }]}
        actions={
          <>
            <LinkButton
              to={`/shop/sales/new?customerId=${customer.customerId}`}
              variant="outline"
              disabled={customer.status !== 'ACTIVE'}
              title={customer.status !== 'ACTIVE' ? 'Only active customers can buy on credit' : undefined}
            >
              <ShoppingCart /> New sale
            </LinkButton>
            <LinkButton
              to={`/shop/payments/new?customerId=${customer.customerId}`}
              variant="success"
              disabled={customer.outstanding <= 0}
              title={customer.outstanding <= 0 ? 'Nothing is outstanding' : undefined}
            >
              <BadgeIndianRupee /> Record payment
            </LinkButton>
            <DropdownMenu>
              <DropdownMenuTrigger asChild>
                <Button variant="outline" size="icon" aria-label="More actions">
                  <MoreHorizontal />
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end">
                <DropdownMenuItem onSelect={() => setDialog('edit')}>
                  <Pencil /> Edit details
                </DropdownMenuItem>
                <DropdownMenuItem onSelect={() => setDialog('limit')}>
                  <CreditCard /> Change credit limit
                </DropdownMenuItem>
                <DropdownMenuItem onSelect={() => setDialog('password')}>
                  <KeyRound /> Reset login password
                </DropdownMenuItem>
                <DropdownMenuSeparator />
                {customer.status !== 'ACTIVE' && (
                  <DropdownMenuItem onSelect={() => setStatusTarget('ACTIVE')}>
                    <CircleCheck /> {customer.status === 'BLOCKED' ? 'Unblock' : 'Reactivate'}
                  </DropdownMenuItem>
                )}
                {customer.status !== 'BLOCKED' && (
                  <DropdownMenuItem variant="destructive" onSelect={() => setStatusTarget('BLOCKED')}>
                    <Ban /> Block customer
                  </DropdownMenuItem>
                )}
                {customer.status !== 'INACTIVE' && (
                  <DropdownMenuItem variant="destructive" onSelect={() => setStatusTarget('INACTIVE')}>
                    <UserX /> Mark inactive
                  </DropdownMenuItem>
                )}
              </DropdownMenuContent>
            </DropdownMenu>
          </>
        }
      />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <KpiCard label="Credit limit" value={formatMoney(customer.creditLimit)} icon={CreditCard} tone="blue" />
        <KpiCard label="Outstanding" value={formatMoney(customer.outstanding)} icon={Wallet} tone="amber" />
        <KpiCard label="Available credit" value={formatMoney(customer.availableCredit)} icon={CircleCheck} tone={customer.availableCredit > 0 ? 'green' : 'red'} />
        <KpiCard
          label="Overdue"
          value={ledgerQuery.data ? formatMoney(ledgerQuery.data.overdueAmount) : '…'}
          hint={duesQuery.data ? `Due soon ${formatMoney(duesQuery.data.dueSoonAmount)}` : undefined}
          icon={AlertTriangle}
          tone="red"
          valueClassName={ledgerQuery.data && ledgerQuery.data.overdueAmount > 0 ? 'text-destructive' : undefined}
        />
      </div>

      <Tabs defaultValue="statement" className="mt-6">
        <TabsList>
          <TabsTrigger value="statement">Statement</TabsTrigger>
          <TabsTrigger value="purchases">Purchases</TabsTrigger>
          <TabsTrigger value="payments">Payments</TabsTrigger>
          <TabsTrigger value="dues">Due dates</TabsTrigger>
          <TabsTrigger value="limits">Credit-limit history</TabsTrigger>
          <TabsTrigger value="profile">Profile</TabsTrigger>
        </TabsList>

        <TabsContent value="statement">
          <Card>
            {ledgerQuery.isPending ? (
              <TableSkeleton />
            ) : ledgerQuery.isError ? (
              <ErrorState error={ledgerQuery.error} onRetry={() => ledgerQuery.refetch()} />
            ) : (
              <TransactionHistory ledger={ledgerQuery.data} saleLink={saleLink} />
            )}
          </Card>
        </TabsContent>

        <TabsContent value="purchases">
          <Card>
            {ledgerQuery.isPending ? (
              <TableSkeleton />
            ) : ledgerQuery.isError ? (
              <ErrorState error={ledgerQuery.error} onRetry={() => ledgerQuery.refetch()} />
            ) : (
              <>
                <div className="flex justify-end border-b px-4 py-2">
                  <LinkButton to={`/shop/sales?customerId=${customer.customerId}&range=all`} variant="ghost" size="sm">
                    <ReceiptText /> View all sales in the sales list
                  </LinkButton>
                </div>
                <PurchasesTable sales={ledgerQuery.data.purchases} saleLink={saleLink} />
              </>
            )}
          </Card>
        </TabsContent>

        <TabsContent value="payments">
          <Card>
            {ledgerQuery.isPending ? (
              <TableSkeleton />
            ) : ledgerQuery.isError ? (
              <ErrorState error={ledgerQuery.error} onRetry={() => ledgerQuery.refetch()} />
            ) : (
              <PaymentsHistoryTable payments={ledgerQuery.data.payments} saleLink={saleLink} paymentLink={(paymentId) => `/shop/payments/${customer.customerId}/${paymentId}`} />
            )}
          </Card>
        </TabsContent>

        <TabsContent value="dues">
          <Card>
            {duesQuery.isPending ? (
              <TableSkeleton />
            ) : duesQuery.isError ? (
              <ErrorState error={duesQuery.error} onRetry={() => duesQuery.refetch()} />
            ) : (
              <>
                <div className="grid gap-3 border-b p-4 text-sm sm:grid-cols-3">
                  <p>
                    Outstanding <span className="tabular ml-1 font-semibold">{formatMoney(duesQuery.data.totalOutstanding)}</span>
                  </p>
                  <p>
                    Due soon <span className="tabular ml-1 font-semibold text-amber-700">{formatMoney(duesQuery.data.dueSoonAmount)}</span>
                  </p>
                  <p>
                    Overdue <span className="tabular ml-1 font-semibold text-destructive">{formatMoney(duesQuery.data.overdueAmount)}</span>
                  </p>
                </div>
                <DuesTable items={duesQuery.data.sales} saleLink={saleLink} />
                <p className="border-t px-4 py-3 text-xs text-muted-foreground">As of {formatDate(duesQuery.data.asOf)}</p>
              </>
            )}
          </Card>
        </TabsContent>

        <TabsContent value="limits">
          <Card>
            <CreditLimitHistoryTable customerId={customer.customerId} />
          </Card>
        </TabsContent>

        <TabsContent value="profile">
          <div className="grid gap-6 lg:grid-cols-2">
            <Card>
              <CardHeader>
                <CardTitle>Customer details</CardTitle>
              </CardHeader>
              <CardContent>
                <DetailList
                  items={[
                    { label: 'Name', value: customer.name },
                    { label: 'Phone', value: customer.phone },
                    { label: 'Status', value: <CustomerStatusBadge status={customer.status} /> },
                    { label: 'Login account', value: customer.hasLoginAccount ? 'Yes' : 'No' },
                    { label: 'Registered', value: formatDateTime(customer.createdAt) },
                    { label: 'Customer no.', value: customerRef(customer.customerId) },
                  ]}
                />
              </CardContent>
            </Card>
            <Card>
              <CardHeader>
                <CardTitle>Credit position</CardTitle>
                <CardDescription>Computed by the server from recorded sales and payments.</CardDescription>
              </CardHeader>
              <CardContent>
                <CreditSummary customer={customer} />
              </CardContent>
            </Card>
          </div>
        </TabsContent>
      </Tabs>

      <EditCustomerDialog customer={customer} open={dialog === 'edit'} onOpenChange={(open) => setDialog(open ? 'edit' : null)} />
      <CreditLimitDialog customer={customer} open={dialog === 'limit'} onOpenChange={(open) => setDialog(open ? 'limit' : null)} />
      <ResetPasswordDialog
        open={dialog === 'password'}
        onOpenChange={(open) => setDialog(open ? 'password' : null)}
        title="Reset customer password"
        description={`Sets a new temporary password for ${customer.name}. They are logged out everywhere and must choose their own password at the next login.`}
        onSubmit={async (newPassword) => {
          await resetPassword.mutateAsync(newPassword);
          toast.success('Password reset', { description: 'Share the temporary password with the customer privately.' });
        }}
      />
      {statusTarget && (
        <ConfirmDialog
          open
          onOpenChange={(open) => !open && setStatusTarget(null)}
          title={STATUS_ACTIONS[statusTarget].title}
          description={STATUS_ACTIONS[statusTarget].description}
          confirmLabel={STATUS_ACTIONS[statusTarget].confirm}
          destructive={STATUS_ACTIONS[statusTarget].destructive}
          loading={setStatus.isPending}
          onConfirm={changeStatus}
        />
      )}
    </>
  );
}
