import { cleanParams, get, post, put } from '@/services/apiClient';
import type { CreateUserRequest, ResetPasswordRequest, UpdateUserProfileRequest, UserResponse } from '@/types/api';

export interface StaffFilter {
  isActive?: boolean;
  search?: string;
}

export const staffService = {
  list: (filter: StaffFilter) => get<UserResponse[]>('/api/shop/staff', { params: cleanParams(filter) }),
  get: (id: number) => get<UserResponse>(`/api/shop/staff/${id}`),
  create: (request: CreateUserRequest) => post<UserResponse>('/api/shop/staff', request),
  update: (id: number, request: UpdateUserProfileRequest) => put<UserResponse>(`/api/shop/staff/${id}`, request),
  deactivate: (id: number) => post<UserResponse>(`/api/shop/staff/${id}/deactivate`),
  activate: (id: number) => post<UserResponse>(`/api/shop/staff/${id}/activate`),
  resetPassword: (id: number, request: ResetPasswordRequest) => post<UserResponse>(`/api/shop/staff/${id}/reset-password`, request),
};
