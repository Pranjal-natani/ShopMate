import { cleanParams, get, http, post } from '@/services/apiClient';
import type {
  CorrectSaleRequest,
  CreateSaleRequest,
  IsoDate,
  RecordedSaleResponse,
  SaleCorrectionResponse,
  SaleCorrectionResultResponse,
  SaleDetailResponse,
  SaleSummaryResponse,
} from '@/types/api';

export interface SalesFilter {
  customerId?: number;
  from?: IsoDate;
  to?: IsoDate;
}

export interface RecordedSale {
  sale: RecordedSaleResponse;
  /** True when the server returned an already recorded sale for the same Idempotency-Key. */
  replayed: boolean;
}

export const salesService = {
  list: (filter: SalesFilter) => get<SaleSummaryResponse[]>('/api/sales', { params: cleanParams(filter) }),
  get: (id: number) => get<SaleDetailResponse>(`/api/sales/${id}`),
  async create(request: CreateSaleRequest, idempotencyKey: string): Promise<RecordedSale> {
    const response = await http.post<RecordedSaleResponse>('/api/sales', request, {
      headers: { 'Idempotency-Key': idempotencyKey },
    });
    return { sale: response.data, replayed: response.headers['idempotent-replayed'] === 'true' };
  },
  /** Shopkeeper only. A stale expectedCorrectionCount is refused (409), so a retry can never apply twice. */
  correct: (id: number, request: CorrectSaleRequest) => post<SaleCorrectionResultResponse>(`/api/sales/${id}/corrections`, request),
  corrections: (id: number) => get<SaleCorrectionResponse[]>(`/api/sales/${id}/corrections`),
};
