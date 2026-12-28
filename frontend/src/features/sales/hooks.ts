import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { invalidateFinancialQueries, queryKeys } from '@/hooks/queryKeys';
import { salesService, type SalesFilter } from '@/services/salesService';
import type { CorrectSaleRequest, CreateSaleRequest } from '@/types/api';

export function useSaleCorrections(id: number, enabled = true) {
  return useQuery({
    queryKey: queryKeys.sales.corrections(id),
    queryFn: () => salesService.corrections(id),
    enabled: enabled && Number.isInteger(id) && id > 0,
  });
}

/** Shopkeeper only. Balances, sales, ledgers and reports are refreshed afterwards, whether the correction succeeded or not. */
export function useCorrectSale(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CorrectSaleRequest) => salesService.correct(id, request),
    onSettled: () => invalidateFinancialQueries(queryClient),
  });
}

export function useSales(filter: SalesFilter, enabled = true) {
  return useQuery({ queryKey: queryKeys.sales.list(filter), queryFn: () => salesService.list(filter), placeholderData: keepPreviousData, enabled });
}

export function useSale(id: number) {
  return useQuery({ queryKey: queryKeys.sales.detail(id), queryFn: () => salesService.get(id), enabled: Number.isInteger(id) && id > 0 });
}

export function useCreateSale() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ request, idempotencyKey }: { request: CreateSaleRequest; idempotencyKey: string }) => salesService.create(request, idempotencyKey),
    onSettled: () => invalidateFinancialQueries(queryClient),
  });
}
