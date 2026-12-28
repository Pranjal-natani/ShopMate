import { AlertTriangle, ArrowRight, CircleCheck, CreditCard, KeyRound, Wallet } from 'lucide-react';
import { Link } from 'react-router-dom';
import { DetailList } from '@/components/common/DetailList';
import { KpiCard } from '@/components/common/KpiCard';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { PaymentAmount } from '@/components/common/PaymentAmount';
import { CustomerStatusBadge, DueStatusBadge, PaymentMethodBadge, SaleStatusBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, EmptyState, ErrorState, InlineAlert, TableSkeleton } from '@/components/feedback/States';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useAuth } from '@/contexts/auth-context';
import { CreditSummary } from '@/features/customers/components/CreditSummary';
import { DuesTable } from '@/features/ledger/DuesTable';
import { PaymentsHistoryTable } from '@/features/ledger/PaymentsHistoryTable';
import { PurchasesTable } from '@/features/ledger/PurchasesTable';
import { sortPaymentsNewestFirst, sortSalesNewestFirst } from '@/features/ledger/sorting';
import { TransactionHistory } from '@/features/ledger/TransactionHistory';
import { useMyAccount } from '@/features/ledger/useMyAccount';
import { useShop } from '@/hooks/useShop';
import { formatDate, formatMoney } from '@/utils/format';
import { customerRef, paymentRef, saleRef } from '@/utils/reference';

const saleLink = (saleId: number) => `/me/purchases/${saleId}`;
const home = { label: 'Dashboard', to: '/me' };

function SectionHeader({ title, description, to }: { title: string; description?: string; to: string }) {
  return (
    <CardHeader className="flex-row items-start justify-between gap-2">
      <div>
        <CardTitle>{title}</CardTitle>
        {description && <CardDescription>{description}</CardDescription>}
      </div>
      <Link to={to} className="inline-flex shrink-0 items-center gap-1 text-sm font-medium text-primary hover:underline">
        View all <ArrowRight className="size-3.5" />
      </Link>
    </CardHeader>
  );
}

export function CustomerDashboardPage() {
  const { user } = useAuth();
  const { data: shop } = useShop();
  const { customer, ledger, dues } = useMyAccount();

  if (customer.isPending) return <CardsSkeleton count={3} />;
  if (customer.isError) return <ErrorState error={customer.error} onRetry={() => customer.refetch()} />;
  const me = customer.data;
  const due = (dues.data?.sales ?? []).filter((item) => item.dueStatus !== 'PAID').slice(0, 5);
  const overdueAmount = dues.data?.overdueAmount ?? 0;

  return (
    <>
      <PageHeader title={`Hello, ${(user?.fullName ?? me.name).split(' ')[0]}`} description={shop?.name} />

      <div className="space-y-6">
        {overdueAmount > 0 && (
          <InlineAlert variant="danger" title={`${formatMoney(overdueAmount)} is overdue`}>
            <span className="flex flex-wrap items-center gap-x-3 gap-y-1">
              Please pay this amount to the shop as soon as possible.
              <Link to="/me/dues" className="font-medium underline">
                See what is due
              </Link>
            </span>
          </InlineAlert>
        )}
        {me.status !== 'ACTIVE' && (
          <InlineAlert variant="warning" title={`Your account is ${me.status.toLowerCase()}`}>
            You cannot buy on credit right now. Please contact the shop.
          </InlineAlert>
        )}

        <div className="grid gap-4 sm:grid-cols-3">
          <KpiCard label="Credit limit" value={formatMoney(me.creditLimit)} icon={CreditCard} tone="blue" />
          <KpiCard label="Outstanding balance" value={formatMoney(me.outstanding)} hint="The amount you still owe" icon={Wallet} tone="amber" />
          <KpiCard label="Available credit" value={formatMoney(me.availableCredit)} hint="What you can still buy on credit" icon={CircleCheck} tone={me.availableCredit > 0 ? 'green' : 'red'} />
        </div>

        <div className="grid gap-6 xl:grid-cols-3">
          <Card>
            <SectionHeader title="Payments due" to="/me/dues" />
            <CardContent className="px-0">
              {dues.isPending ? (
                <TableSkeleton rows={3} columns={2} />
              ) : dues.isError ? (
                <ErrorState error={dues.error} onRetry={() => dues.refetch()} />
              ) : due.length === 0 ? (
                <EmptyState title="Nothing to pay" description="You have no pending payments." className="py-8" />
              ) : (
                <ul className="divide-y">
                  {due.map((item) => (
                    <li key={item.saleId}>
                      <Link to={saleLink(item.saleId)} className="flex items-center justify-between gap-3 px-5 py-3 hover:bg-muted/40">
                        <span>
                          <span className="block text-sm font-medium">Due {formatDate(item.dueDate)}</span>
                          <span className="block text-xs text-muted-foreground">{saleRef(item.saleId)}</span>
                        </span>
                        <span className="flex flex-col items-end gap-1">
                          <span className="tabular text-sm font-semibold">{formatMoney(item.outstandingAmount)}</span>
                          <DueStatusBadge status={item.dueStatus} />
                        </span>
                      </Link>
                    </li>
                  ))}
                </ul>
              )}
            </CardContent>
          </Card>

          <Card>
            <SectionHeader title="Recent purchases" to="/me/purchases" />
            <CardContent className="px-0">
              {ledger.isPending ? (
                <TableSkeleton rows={3} columns={2} />
              ) : ledger.isError ? (
                <ErrorState error={ledger.error} onRetry={() => ledger.refetch()} />
              ) : ledger.data.purchases.length === 0 ? (
                <EmptyState title="No purchases yet" className="py-8" />
              ) : (
                <ul className="divide-y">
                  {sortSalesNewestFirst(ledger.data.purchases)
                    .slice(0, 5)
                    .map((sale) => (
                      <li key={sale.saleId}>
                        <Link to={saleLink(sale.saleId)} className="flex items-center justify-between gap-3 px-5 py-3 hover:bg-muted/40">
                          <span>
                            <span className="block text-sm font-medium">{formatDate(sale.saleDate)}</span>
                            <span className="block text-xs text-muted-foreground">
                              {saleRef(sale.saleId)} · {sale.items.length} item{sale.items.length === 1 ? '' : 's'}
                            </span>
                          </span>
                          <span className="flex flex-col items-end gap-1">
                            <span className="tabular text-sm font-medium">{formatMoney(sale.totalAmount)}</span>
                            <SaleStatusBadge status={sale.status} isOverdue={sale.isOverdue} />
                          </span>
                        </Link>
                      </li>
                    ))}
                </ul>
              )}
            </CardContent>
          </Card>

          <Card>
            <SectionHeader title="Recent payments" to="/me/payments" />
            <CardContent className="px-0">
              {ledger.isPending ? (
                <TableSkeleton rows={3} columns={2} />
              ) : ledger.isError ? (
                <ErrorState error={ledger.error} onRetry={() => ledger.refetch()} />
              ) : ledger.data.payments.length === 0 ? (
                <EmptyState title="No payments yet" className="py-8" />
              ) : (
                <ul className="divide-y">
                  {sortPaymentsNewestFirst(ledger.data.payments)
                    .slice(0, 5)
                    .map((payment) => (
                      <li key={payment.paymentId} className="flex items-center justify-between gap-3 px-5 py-3">
                        <span>
                          <span className="block text-sm font-medium">{formatDate(payment.paymentDate)}</span>
                          <span className="block text-xs text-muted-foreground">{paymentRef(payment.paymentId)}</span>
                        </span>
                        <span className="flex flex-col items-end gap-1">
                          <PaymentAmount amount={payment.amount} isReversed={payment.isReversed} className="text-sm" />
                          <PaymentMethodBadge method={payment.method} />
                        </span>
                      </li>
                    ))}
                </ul>
              )}
            </CardContent>
          </Card>
        </div>
      </div>
    </>
  );
}

export function MyPurchasesPage() {
  const { customer, ledger } = useMyAccount();
  const error = customer.error ?? ledger.error;
  return (
    <>
      <PageHeader title="My purchases" description="Select a purchase to see its items and the payments applied to it." breadcrumbs={[home, { label: 'My purchases' }]} />
      <Card>
        {customer.isPending || ledger.isPending ? (
          <TableSkeleton />
        ) : error ? (
          <ErrorState error={error} onRetry={() => (customer.isError ? customer.refetch() : ledger.refetch())} />
        ) : (
          ledger.data && <PurchasesTable sales={ledger.data.purchases} saleLink={saleLink} />
        )}
      </Card>
    </>
  );
}

export function MyPaymentsPage() {
  const { customer, ledger } = useMyAccount();
  const error = customer.error ?? ledger.error;
  return (
    <>
      <PageHeader title="My payments" description="Payments recorded by the shop. Each payment is applied to your oldest unpaid purchase first." breadcrumbs={[home, { label: 'My payments' }]} />
      <Card>
        {customer.isPending || ledger.isPending ? (
          <TableSkeleton />
        ) : error ? (
          <ErrorState error={error} onRetry={() => (customer.isError ? customer.refetch() : ledger.refetch())} />
        ) : (
          ledger.data && <PaymentsHistoryTable payments={ledger.data.payments} saleLink={saleLink} />
        )}
      </Card>
    </>
  );
}

export function MyDuesPage() {
  const { customer, dues } = useMyAccount();
  const error = customer.error ?? dues.error;
  return (
    <>
      <PageHeader title="My dues" description="Each purchase must be paid within 7 days of the purchase date." breadcrumbs={[home, { label: 'My dues' }]} />
      {customer.isPending || dues.isPending ? (
        <CardsSkeleton count={3} />
      ) : error ? (
        <ErrorState error={error} onRetry={() => (customer.isError ? customer.refetch() : dues.refetch())} />
      ) : (
        dues.data && (
          <>
            <div className="grid gap-4 sm:grid-cols-3">
              <KpiCard label="Outstanding balance" value={formatMoney(dues.data.totalOutstanding)} icon={Wallet} tone="amber" />
              <KpiCard label="Due soon" value={formatMoney(dues.data.dueSoonAmount)} hint="Falls due in the next few days" icon={CircleCheck} tone="blue" />
              <KpiCard label="Overdue" value={formatMoney(dues.data.overdueAmount)} icon={AlertTriangle} tone="red" valueClassName={dues.data.overdueAmount > 0 ? 'text-destructive' : undefined} />
            </div>
            <Card className="mt-6">
              <DuesTable items={dues.data.sales} saleLink={saleLink} />
              <p className="border-t px-4 py-3 text-xs text-muted-foreground">As of {formatDate(dues.data.asOf)}</p>
            </Card>
          </>
        )
      )}
    </>
  );
}

export function MyStatementPage() {
  const { customer, ledger } = useMyAccount();
  const error = customer.error ?? ledger.error;
  return (
    <>
      <PageHeader title="Statement" description="All your purchases and payments, newest first." breadcrumbs={[home, { label: 'Statement' }]} />
      {customer.isPending || ledger.isPending ? (
        <TableSkeleton />
      ) : error ? (
        <ErrorState error={error} onRetry={() => (customer.isError ? customer.refetch() : ledger.refetch())} />
      ) : (
        ledger.data && (
          <div className="grid items-start gap-6 xl:grid-cols-3">
            <Card>
              <CardHeader>
                <CardTitle>Your credit</CardTitle>
                <CardDescription>As of {formatDate(ledger.data.asOf)}</CardDescription>
              </CardHeader>
              <CardContent>{customer.data && <CreditSummary customer={customer.data} showEligibility={false} />}</CardContent>
            </Card>
            <Card className="xl:col-span-2">
              <TransactionHistory ledger={ledger.data} saleLink={saleLink} />
            </Card>
          </div>
        )
      )}
    </>
  );
}

export function MyProfilePage() {
  const { user } = useAuth();
  const { customer } = useMyAccount();
  return (
    <>
      <PageHeader title="My profile" breadcrumbs={[home, { label: 'My profile' }]} />
      {customer.isPending ? (
        <CardsSkeleton count={2} />
      ) : customer.isError ? (
        <ErrorState error={customer.error} onRetry={() => customer.refetch()} />
      ) : (
        <div className="grid items-start gap-6 lg:grid-cols-3">
          <Card className="lg:col-span-2">
            <CardHeader>
              <CardTitle>{customer.data.name}</CardTitle>
              <CardDescription>{customerRef(customer.data.customerId)}</CardDescription>
            </CardHeader>
            <CardContent>
              <DetailList
                items={[
                  { label: 'Phone', value: customer.data.phone },
                  { label: 'Login email', value: user?.email ?? '—' },
                  { label: 'Account', value: <CustomerStatusBadge status={customer.data.status} /> },
                  { label: 'Credit limit', value: formatMoney(customer.data.creditLimit) },
                  { label: 'Available credit', value: formatMoney(customer.data.availableCredit) },
                ]}
              />
              <p className="mt-6 text-xs text-muted-foreground">To change your name, phone number or credit limit, please contact the shop.</p>
            </CardContent>
          </Card>
          <Card>
            <CardHeader>
              <CardTitle>Password</CardTitle>
              <CardDescription>Changing your password logs you out on other devices.</CardDescription>
            </CardHeader>
            <CardContent>
              <LinkButton to="/change-password" variant="outline" className="w-full">
                <KeyRound /> Change password
              </LinkButton>
            </CardContent>
          </Card>
        </div>
      )}
    </>
  );
}
