import { Check, UserRound, X } from 'lucide-react';
import { useState } from 'react';
import { SearchInput } from '@/components/common/SearchInput';
import { CustomerStatusBadge } from '@/components/common/StatusBadges';
import { ErrorState } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useCustomerSearch } from '@/features/customers/hooks';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import { cn } from '@/lib/utils';
import type { CustomerResponse } from '@/types/api';
import { formatMoney } from '@/utils/format';
import { customerRef } from '@/utils/reference';

export function CustomerPicker({
  selected,
  onSelect,
  onClear,
  autoFocus,
}: {
  selected: CustomerResponse | null;
  onSelect: (customer: CustomerResponse) => void;
  onClear: () => void;
  autoFocus?: boolean;
}) {
  const [search, setSearch] = useState('');
  const debounced = useDebouncedValue(search.trim(), 300);
  const query = useCustomerSearch({ search: debounced || undefined, page: 1, pageSize: 8 }, selected === null);

  if (selected) {
    return (
      <div className="flex items-center justify-between gap-3 rounded-lg border bg-muted/40 px-4 py-3">
        <div className="flex min-w-0 items-center gap-3">
          <span className="flex size-9 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
            <UserRound className="size-4" />
          </span>
          <div className="min-w-0">
            <p className="truncate font-medium">{selected.name}</p>
            <p className="text-xs text-muted-foreground">
              {selected.phone} · {customerRef(selected.customerId)}
            </p>
          </div>
        </div>
        <Button variant="ghost" size="sm" onClick={onClear} aria-label="Change customer">
          <X /> Change
        </Button>
      </div>
    );
  }

  const items = query.data?.items ?? [];
  return (
    <div className="space-y-2">
      <SearchInput value={search} onChange={setSearch} placeholder="Search by name or phone" className="sm:max-w-none" autoFocus={autoFocus} label="Search customers" />
      <div className="max-h-72 overflow-y-auto rounded-lg border">
        {query.isPending ? (
          <div className="space-y-2 p-3">
            <Skeleton className="h-10" />
            <Skeleton className="h-10" />
            <Skeleton className="h-10" />
          </div>
        ) : query.isError ? (
          <ErrorState error={query.error} onRetry={() => query.refetch()} className="py-6" />
        ) : items.length === 0 ? (
          <p className="px-4 py-6 text-center text-sm text-muted-foreground">{debounced ? 'No customers match this search.' : 'No customers registered yet.'}</p>
        ) : (
          <ul aria-label="Matching customers">
            {items.map((customer) => (
              <li key={customer.customerId}>
                <button
                  type="button"
                  aria-label={`Select ${customer.name}, ${customer.phone}${customer.status === 'ACTIVE' ? '' : `, ${customer.status.toLowerCase()}`}`}
                  onClick={() => onSelect(customer)}
                  className={cn('flex w-full items-center justify-between gap-3 border-b px-4 py-2.5 text-left last:border-0 hover:bg-accent focus-visible:bg-accent focus-visible:outline-none')}
                >
                  <span className="min-w-0">
                    <span className="block truncate text-sm font-medium">{customer.name}</span>
                    <span className="block text-xs text-muted-foreground">{customer.phone}</span>
                  </span>
                  <span className="flex shrink-0 items-center gap-2 text-right">
                    <span className="hidden text-xs text-muted-foreground sm:block">
                      Available <span className="tabular font-medium text-foreground">{formatMoney(customer.availableCredit)}</span>
                    </span>
                    {customer.status === 'ACTIVE' ? <Check className="size-4 text-muted-foreground" aria-hidden /> : <CustomerStatusBadge status={customer.status} />}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
      {query.data && query.data.totalCount > items.length && (
        <p className="text-xs text-muted-foreground">Showing {items.length} of {query.data.totalCount}. Refine the search to find others.</p>
      )}
    </div>
  );
}
