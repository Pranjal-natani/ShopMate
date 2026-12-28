import { useMutation, useQueryClient } from '@tanstack/react-query';
import { invalidateFinancialQueries } from '@/hooks/queryKeys';
import { paymentService } from '@/services/paymentService';
import type { RecordPaymentRequest } from '@/types/api';

export function useRecordPayment() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ request, idempotencyKey }: { request: RecordPaymentRequest; idempotencyKey: string }) => paymentService.record(request, idempotencyKey),
    onSettled: () => invalidateFinancialQueries(queryClient),
  });
}

/** Shopkeeper only. Balances, sales and reports are refreshed afterwards, whether the reversal succeeded or not. */
export function useReversePayment() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ paymentId, reason }: { paymentId: number; reason: string }) => paymentService.reverse(paymentId, reason),
    onSettled: () => invalidateFinancialQueries(queryClient),
  });
}
