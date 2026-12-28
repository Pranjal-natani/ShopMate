import { Link } from 'react-router-dom';
import { Skeleton } from '@/components/ui/skeleton';
import { useCustomer, useCustomerDirectory } from '@/features/customers/hooks';
import { customerRef } from '@/utils/reference';

/**
 * Customer name for lists that only carry a customer id. Names come from one cached directory (paged customer
 * search); only ids missing from it (very large shops, brand-new customers) are fetched individually.
 */
export function CustomerName({ customerId, to }: { customerId: number; to?: string }) {
  const directory = useCustomerDirectory();
  const known = directory.data?.get(customerId);
  const needsLookup = (directory.isSuccess && known === undefined) || directory.isError;
  const single = useCustomer(needsLookup ? customerId : null);

  if (directory.isPending || (needsLookup && single.isPending)) return <Skeleton className="inline-block h-4 w-24 align-middle" />;
  const label = known ?? single.data?.name ?? customerRef(customerId);
  return to ? (
    <Link to={to} className="font-medium hover:text-primary hover:underline">
      {label}
    </Link>
  ) : (
    <span className="font-medium">{label}</span>
  );
}
