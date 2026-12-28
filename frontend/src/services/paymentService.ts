import { http, post } from '@/services/apiClient';
import type { RecordedPaymentResponse, RecordPaymentRequest, ReversedPaymentResponse } from '@/types/api';

export interface RecordedPayment {
  payment: RecordedPaymentResponse;
  replayed: boolean;
}

/** Recording and reversing payments (Shopkeeper only). Payment history comes from the ledger and the payment report. */
export const paymentService = {
  async record(request: RecordPaymentRequest, idempotencyKey: string): Promise<RecordedPayment> {
    const response = await http.post<RecordedPaymentResponse>('/api/payments', request, {
      headers: { 'Idempotency-Key': idempotencyKey },
    });
    return { payment: response.data, replayed: response.headers['idempotent-replayed'] === 'true' };
  },
  /** A payment can be reversed only once; a repeated request is refused (409). */
  reverse: (paymentId: number, reason: string) => post<ReversedPaymentResponse>(`/api/payments/${paymentId}/reversal`, { reason }),
};
