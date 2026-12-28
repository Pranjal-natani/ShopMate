import type { QueryClient } from '@tanstack/react-query';
import type { DateRange } from '@/types/api';
import type { CustomerSearch } from '@/services/customerService';
import type { SalesFilter } from '@/services/salesService';
import type { StaffFilter } from '@/services/staffService';

/** TanStack Query keys. Prefix keys are used for cache invalidation after mutations. */
export const queryKeys = {
  me: ['auth', 'me'] as const,
  shop: ['shop'] as const,
  shopkeeper: ['admin', 'shopkeeper'] as const,
  staff: {
    all: ['staff'] as const,
    list: (filter: StaffFilter) => ['staff', 'list', filter] as const,
    detail: (id: number) => ['staff', 'detail', id] as const,
  },
  customers: {
    all: ['customers'] as const,
    search: (query: CustomerSearch) => ['customers', 'search', query] as const,
    detail: (id: number) => ['customers', 'detail', id] as const,
    me: ['customers', 'me'] as const,
    directory: ['customers', 'directory'] as const,
    ledger: (id: number) => ['customers', 'ledger', id] as const,
    dues: (id: number) => ['customers', 'dues', id] as const,
    creditHistory: (id: number, page: number, pageSize: number) => ['customers', 'credit-history', id, page, pageSize] as const,
  },
  products: {
    all: ['products'] as const,
    list: (search: string) => ['products', 'list', search] as const,
    detail: (id: number) => ['products', 'detail', id] as const,
  },
  sales: {
    all: ['sales'] as const,
    list: (filter: SalesFilter) => ['sales', 'list', filter] as const,
    detail: (id: number) => ['sales', 'detail', id] as const,
    corrections: (id: number) => ['sales', 'corrections', id] as const,
  },
  reports: {
    all: ['reports'] as const,
    details: (range: DateRange) => ['reports', 'details', range] as const,
  },
  notifications: {
    all: ['notifications'] as const,
    list: (unreadOnly: boolean) => ['notifications', 'list', unreadOnly] as const,
  },
};

/**
 * Marks everything that shows amounts as stale after a sale, correction, payment or reversal (whether it succeeded or
 * not): sales, customer balances and ledgers, and reports. Active queries refetch in the background; the mutation does
 * not wait for them.
 */
export function invalidateFinancialQueries(queryClient: QueryClient): void {
  void queryClient.invalidateQueries({ queryKey: queryKeys.sales.all });
  void queryClient.invalidateQueries({ queryKey: queryKeys.customers.all });
  void queryClient.invalidateQueries({ queryKey: queryKeys.reports.all });
}
