import { UserPlus } from 'lucide-react';
import { useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { PageHeader } from '@/components/common/PageHeader';
import { Pagination } from '@/components/common/Pagination';
import { SearchInput } from '@/components/common/SearchInput';
import { CustomerStatusBadge } from '@/components/common/StatusBadges';
import { DataTable } from '@/components/tables/DataTable';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { CreateCustomerDialog } from '@/features/customers/components/CustomerDialogs';
import { useCustomerSearch } from '@/features/customers/hooks';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import { cn } from '@/lib/utils';
import { formatMoney } from '@/utils/format';
import { clampPage } from '@/utils/paging';

const PAGE_SIZE = 20;

export default function CustomersPage({ basePath, canManage }: { basePath: string; canManage: boolean }) {
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const [search, setSearch] = useState(params.get('q') ?? '');
  const [creating, setCreating] = useState(false);
  const page = Math.max(1, Number(params.get('page')) || 1);
  const debounced = useDebouncedValue(search.trim(), 300);
  const query = useCustomerSearch({ search: debounced || undefined, page, pageSize: PAGE_SIZE });
  // A page beyond the last one (old link, fewer results) is corrected by the pagination; show loading meanwhile.
  const outOfRange = !!query.data && query.data.totalCount > 0 && clampPage(page, query.data.totalPages) !== page;

  const updateSearch = (value: string) => {
    setSearch(value);
    const next = new URLSearchParams(params);
    if (value.trim()) next.set('q', value.trim());
    else next.delete('q');
    next.delete('page');
    setParams(next, { replace: true });
  };

  const setPage = (value: number) => {
    const next = new URLSearchParams(params);
    if (value <= 1) next.delete('page');
    else next.set('page', String(value));
    // Corrections of an out-of-range page replace the history entry instead of adding one.
    setParams(next, { replace: clampPage(page, query.data?.totalPages ?? 0) !== page });
  };

  return (
    <>
      <PageHeader
        title="Customers"
        description={canManage ? 'Register customers, manage credit limits and review their accounts.' : 'Look up customers and their available credit.'}
        breadcrumbs={[{ label: 'Dashboard', to: basePath }, { label: 'Customers' }]}
        actions={
          canManage && (
            <Button onClick={() => setCreating(true)}>
              <UserPlus /> Register customer
            </Button>
          )
        }
      />
      <Card>
        <div className="flex flex-col gap-3 border-b p-4 sm:flex-row sm:items-center sm:justify-between">
          <SearchInput value={search} onChange={updateSearch} placeholder="Search name or phone" label="Search customers" />
          {query.data && <p className="text-sm text-muted-foreground">{query.data.totalCount} customer{query.data.totalCount === 1 ? '' : 's'}</p>}
        </div>
        <DataTable
          rows={query.data?.items}
          rowKey={(customer) => customer.customerId}
          isLoading={query.isPending || outOfRange}
          error={query.error}
          onRetry={() => query.refetch()}
          emptyTitle={debounced ? 'No customers match this search' : 'No customers yet'}
          emptyDescription={debounced ? 'Try a different name or phone number.' : canManage ? 'Register the first customer to start selling on credit.' : undefined}
          rowHref={(customer) => `${basePath}/customers/${customer.customerId}`}
          rowLabel={(customer) => `Open ${customer.name}`}
          columns={[
            {
              key: 'name',
              header: 'Customer',
              cell: (customer) => (
                <div>
                  <p className="font-medium">{customer.name}</p>
                  <p className="text-xs text-muted-foreground">{customer.phone}</p>
                </div>
              ),
            },
            { key: 'limit', header: 'Credit limit', align: 'right', hideOnMobile: true, cell: (customer) => formatMoney(customer.creditLimit) },
            { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (customer) => <span className={cn(customer.outstanding > 0 && 'font-medium text-amber-700')}>{formatMoney(customer.outstanding)}</span> },
            {
              key: 'available',
              header: 'Available',
              align: 'right',
              cell: (customer) => <span className={cn('font-medium', customer.availableCredit > 0 ? 'text-emerald-700' : 'text-destructive')}>{formatMoney(customer.availableCredit)}</span>,
            },
            { key: 'status', header: 'Account', cell: (customer) => <CustomerStatusBadge status={customer.status} /> },
          ]}
        />
        {query.data && (
          <Pagination
            page={query.data.page}
            pageSize={query.data.pageSize}
            totalCount={query.data.totalCount}
            totalPages={query.data.totalPages}
            onPageChange={setPage}
            disabled={query.isFetching}
          />
        )}
      </Card>
      {canManage && <CreateCustomerDialog open={creating} onOpenChange={setCreating} onCreated={(customer) => navigate(`${basePath}/customers/${customer.customerId}`)} />}
    </>
  );
}
