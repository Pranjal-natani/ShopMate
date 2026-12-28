import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { queryKeys } from '@/hooks/queryKeys';
import { productService } from '@/services/productService';
import type { ProductResponse, SaveProductRequest } from '@/types/api';

export function useActiveProducts(search: string) {
  return useQuery({ queryKey: queryKeys.products.list(search), queryFn: () => productService.listActive(search || undefined), placeholderData: keepPreviousData });
}

/**
 * Returns a function that loads the active products from the server now, ignoring any cached copy (staleTime 0), and
 * stores them in the cache entry of the unfiltered product list. Errors reach the caller.
 */
export function useFetchCurrentProducts(): () => Promise<ProductResponse[]> {
  const queryClient = useQueryClient();
  return () => queryClient.fetchQuery({ queryKey: queryKeys.products.list(''), queryFn: () => productService.listActive(), staleTime: 0 });
}

function useProductMutation<TVariables>(mutationFn: (variables: TVariables) => Promise<ProductResponse>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSuccess: (product) => queryClient.setQueryData(queryKeys.products.detail(product.productId), product),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.products.all }),
  });
}

export function useCreateProduct() {
  return useProductMutation((request: SaveProductRequest) => productService.create(request));
}

export function useUpdateProduct() {
  return useProductMutation(({ id, request }: { id: number; request: SaveProductRequest }) => productService.update(id, request));
}

export function useDeactivateProduct() {
  return useProductMutation((id: number) => productService.deactivate(id));
}
