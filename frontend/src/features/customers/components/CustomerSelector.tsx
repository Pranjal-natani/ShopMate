import type { UseQueryResult } from '@tanstack/react-query';
import { RefreshCw } from 'lucide-react';
import { InlineAlert } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { CustomerPicker } from '@/features/customers/components/CustomerPicker';
import type { CustomerResponse } from '@/types/api';
import { ApiError, errorMessage } from '@/utils/errors';
import { customerRef } from '@/utils/reference';

/**
 * Customer choice for the sale and payment pages. The selected customer is loaded fresh from the server; if that
 * fails (unknown id in the link, network error) the error is shown and another customer can still be chosen.
 */
export function CustomerSelector({
  customerId,
  query,
  onSelect,
  onClear,
  autoFocus,
}: {
  customerId: number | null;
  query: UseQueryResult<CustomerResponse>;
  onSelect: (customer: CustomerResponse) => void;
  onClear: () => void;
  autoFocus?: boolean;
}) {
  if (customerId !== null && query.isPending) return <Skeleton className="h-16" aria-label="Loading customer" />;

  if (customerId !== null && query.isError) {
    const notFound = query.error instanceof ApiError && query.error.status === 404;
    return (
      <div className="space-y-3">
        <InlineAlert variant="danger" title={notFound ? `${customerRef(customerId)} was not found` : 'Could not load the selected customer'}>
          <p>{notFound ? 'The link may be out of date. Choose the customer below.' : errorMessage(query.error)}</p>
          <div className="mt-2 flex flex-wrap gap-2">
            {!notFound && (
              <Button size="sm" variant="outline" onClick={() => query.refetch()}>
                <RefreshCw /> Try again
              </Button>
            )}
            <Button size="sm" variant="outline" onClick={onClear}>
              Clear selection
            </Button>
          </div>
        </InlineAlert>
        <CustomerPicker selected={null} onSelect={onSelect} onClear={onClear} />
      </div>
    );
  }

  return <CustomerPicker selected={customerId !== null ? (query.data ?? null) : null} onSelect={onSelect} onClear={onClear} autoFocus={autoFocus} />;
}
