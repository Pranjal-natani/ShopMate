import { cleanParams, get, patch, post, put } from '@/services/apiClient';
import type {
  CreateCustomerRequest,
  CreditLimitHistoryResponse,
  CustomerResponse,
  CustomerSearchResponse,
  CustomerStatus,
  DuesResponse,
  LedgerResponse,
  ResetPasswordRequest,
  UpdateCustomerRequest,
} from '@/types/api';

export interface CustomerSearch {
  search?: string;
  page?: number;
  pageSize?: number;
}

export const customerService = {
  search: (query: CustomerSearch) => get<CustomerSearchResponse>('/api/customers', { params: cleanParams(query) }),
  get: (id: number) => get<CustomerResponse>(`/api/customers/${id}`),
  me: () => get<CustomerResponse>('/api/customers/me'),
  create: (request: CreateCustomerRequest) => post<CustomerResponse>('/api/customers', request),
  update: (id: number, request: UpdateCustomerRequest) => put<CustomerResponse>(`/api/customers/${id}`, request),
  setCreditLimit: (id: number, creditLimit: number) => patch<CustomerResponse>(`/api/customers/${id}/credit-limit`, { creditLimit }),
  setStatus: (id: number, status: CustomerStatus) => patch<CustomerResponse>(`/api/customers/${id}/status`, { status }),
  resetPassword: (id: number, request: ResetPasswordRequest) => post<void>(`/api/customers/${id}/reset-password`, request),
  creditLimitHistory: (id: number, page: number, pageSize: number) =>
    get<CreditLimitHistoryResponse>(`/api/customers/${id}/credit-limit-history`, { params: { page, pageSize } }),
  ledger: (id: number) => get<LedgerResponse>(`/api/customers/${id}/ledger`),
  dues: (id: number) => get<DuesResponse>(`/api/customers/${id}/dues`),
};
