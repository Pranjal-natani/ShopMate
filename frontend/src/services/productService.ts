import { cleanParams, get, post, put } from '@/services/apiClient';
import type { ProductResponse, SaveProductRequest } from '@/types/api';

export const productService = {
  /** Active products only (the API does not list deactivated ones). */
  listActive: (search?: string) => get<ProductResponse[]>('/api/products', { params: cleanParams({ search }) }),
  get: (id: number) => get<ProductResponse>(`/api/products/${id}`),
  create: (request: SaveProductRequest) => post<ProductResponse>('/api/products', request),
  update: (id: number, request: SaveProductRequest) => put<ProductResponse>(`/api/products/${id}`, request),
  deactivate: (id: number) => post<ProductResponse>(`/api/products/${id}/deactivate`),
};
