import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { queryKeys } from '@/hooks/queryKeys';
import { customerService, type CustomerSearch } from '@/services/customerService';
import type { CreateCustomerRequest, CustomerResponse, CustomerStatus, UpdateCustomerRequest } from '@/types/api';

export function useCustomerSearch(query: CustomerSearch, enabled = true) {
  return useQuery({
    queryKey: queryKeys.customers.search(query),
    queryFn: () => customerService.search(query),
    placeholderData: keepPreviousData,
    enabled,
  });
}

/** Most customers the name directory loads (10 pages of 100); names beyond this are looked up one by one. */
export const DIRECTORY_MAX_PAGES = 10;

/**
 * Customer id -> name, from the paged customer search (100 per request) instead of one request per row.
 * Used by sales lists, which only carry customer ids. Shopkeeper and Staff only.
 */
export function useCustomerDirectory(enabled = true) {
  return useQuery({
    queryKey: queryKeys.customers.directory,
    enabled,
    staleTime: 5 * 60_000,
    queryFn: async () => {
      const names = new Map<number, string>();
      let page = 1;
      let totalPages: number;
      do {
        const result = await customerService.search({ page, pageSize: 100 });
        for (const customer of result.items) names.set(customer.customerId, customer.name);
        totalPages = result.totalPages;
        page++;
      } while (page <= totalPages && page <= DIRECTORY_MAX_PAGES);
      return names;
    },
  });
}

export function useCustomer(id: number | null | undefined) {
  return useQuery({
    queryKey: queryKeys.customers.detail(id ?? 0),
    queryFn: () => customerService.get(id as number),
    enabled: typeof id === 'number' && id > 0,
  });
}

export function useMyCustomer() {
  return useQuery({ queryKey: queryKeys.customers.me, queryFn: customerService.me, staleTime: 30_000 });
}

export function useLedger(id: number | null | undefined) {
  return useQuery({
    queryKey: queryKeys.customers.ledger(id ?? 0),
    queryFn: () => customerService.ledger(id as number),
    enabled: typeof id === 'number' && id > 0,
  });
}

export function useDues(id: number | null | undefined) {
  return useQuery({
    queryKey: queryKeys.customers.dues(id ?? 0),
    queryFn: () => customerService.dues(id as number),
    enabled: typeof id === 'number' && id > 0,
  });
}

export function useCreditLimitHistory(id: number, page: number, pageSize: number) {
  return useQuery({
    queryKey: queryKeys.customers.creditHistory(id, page, pageSize),
    queryFn: () => customerService.creditLimitHistory(id, page, pageSize),
    placeholderData: keepPreviousData,
  });
}

/** Customer changes affect balances, lists and reports; refresh them all. */
function useCustomerMutation<TVariables>(mutationFn: (variables: TVariables) => Promise<CustomerResponse>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSuccess: (customer) => {
      queryClient.setQueryData(queryKeys.customers.detail(customer.customerId), customer);
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.customers.all });
      void queryClient.invalidateQueries({ queryKey: queryKeys.reports.all });
    },
  });
}

export function useCreateCustomer() {
  return useCustomerMutation((request: CreateCustomerRequest) => customerService.create(request));
}

export function useUpdateCustomer(id: number) {
  return useCustomerMutation((request: UpdateCustomerRequest) => customerService.update(id, request));
}

export function useSetCreditLimit(id: number) {
  return useCustomerMutation((creditLimit: number) => customerService.setCreditLimit(id, creditLimit));
}

export function useSetCustomerStatus(id: number) {
  return useCustomerMutation((status: CustomerStatus) => customerService.setStatus(id, status));
}

export function useResetCustomerPassword(id: number) {
  return useMutation({ mutationFn: (newPassword: string) => customerService.resetPassword(id, { newPassword }) });
}
