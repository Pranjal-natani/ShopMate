import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { queryKeys } from '@/hooks/queryKeys';
import { shopService } from '@/services/shopService';
import type { CreateUserRequest, ShopDetailsRequest, ShopResponse, UpdateUserProfileRequest } from '@/types/api';
import { ApiError } from '@/utils/errors';

/** The initial Shopkeeper account; null until the Admin creates it (404). */
export function useShopkeeper(enabled = true) {
  return useQuery({
    queryKey: queryKeys.shopkeeper,
    enabled,
    queryFn: async () => {
      try {
        return await shopService.getShopkeeper();
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      }
    },
  });
}

function useShopMutation(mutationFn: (request: ShopDetailsRequest) => Promise<ShopResponse>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSuccess: (shop) => queryClient.setQueryData(queryKeys.shop, shop),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.shop }),
  });
}

export function useInitializeShop() {
  return useShopMutation(shopService.initializeShop);
}

export function useUpdateShop() {
  return useShopMutation(shopService.updateShop);
}

export function useCreateShopkeeper() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateUserRequest) => shopService.createShopkeeper(request),
    onSuccess: (account) => queryClient.setQueryData(queryKeys.shopkeeper, account),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.shopkeeper }),
  });
}

export function useShopkeeperActions() {
  const queryClient = useQueryClient();
  const onSuccess = (account: Awaited<ReturnType<typeof shopService.getShopkeeper>>) => queryClient.setQueryData(queryKeys.shopkeeper, account);
  return {
    update: useMutation({ mutationFn: (request: UpdateUserProfileRequest) => shopService.updateShopkeeper(request), onSuccess }),
    activate: useMutation({ mutationFn: shopService.activateShopkeeper, onSuccess }),
    deactivate: useMutation({ mutationFn: shopService.deactivateShopkeeper, onSuccess }),
    resetPassword: useMutation({ mutationFn: (newPassword: string) => shopService.resetShopkeeperPassword({ newPassword }), onSuccess }),
  };
}
