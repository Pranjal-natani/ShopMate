import { get, post } from '@/services/apiClient';
import type { ChangePasswordRequest, LoginRequest, LoginResponse, UserResponse } from '@/types/api';

export const authService = {
  login: (request: LoginRequest) => post<LoginResponse>('/api/auth/login', request),
  logout: () => post<void>('/api/auth/logout'),
  me: () => get<UserResponse>('/api/auth/me'),
  changePassword: (request: ChangePasswordRequest) => post<void>('/api/auth/change-password', request),
};
