import { get, post, put } from '@/services/apiClient';
import type { CreateUserRequest, ShopDetailsRequest, ResetPasswordRequest, ShopResponse, UpdateUserProfileRequest, UserResponse } from '@/types/api';

export const shopService = {
  getShop: () => get<ShopResponse>('/api/shop'),
  initializeShop: (request: ShopDetailsRequest) => post<ShopResponse>('/api/admin/shop', request),
  updateShop: (request: ShopDetailsRequest) => put<ShopResponse>('/api/admin/shop', request),
  getShopkeeper: () => get<UserResponse>('/api/admin/shopkeeper'),
  createShopkeeper: (request: CreateUserRequest) => post<UserResponse>('/api/admin/shopkeeper', request),
  updateShopkeeper: (request: UpdateUserProfileRequest) => put<UserResponse>('/api/admin/shopkeeper', request),
  deactivateShopkeeper: () => post<UserResponse>('/api/admin/shopkeeper/deactivate'),
  activateShopkeeper: () => post<UserResponse>('/api/admin/shopkeeper/activate'),
  resetShopkeeperPassword: (request: ResetPasswordRequest) => post<UserResponse>('/api/admin/shopkeeper/reset-password', request),
};
