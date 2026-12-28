// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, renderHook, waitFor } from '@testing-library/react';
import type { ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { useActiveProducts, useFetchCurrentProducts } from '@/features/products/hooks';
import { queryKeys } from '@/hooks/queryKeys';
import { productService } from '@/services/productService';
import type { ProductResponse } from '@/types/api';

vi.mock('@/services/productService', () => ({ productService: { listActive: vi.fn() } }));

const rice = (sellingPrice: number): ProductResponse => ({
  productId: 3,
  name: 'Basmati Rice',
  unit: 'KG',
  sellingPrice,
  isActive: true,
  createdAt: '2026-12-01T00:00:00Z',
  updatedAt: null,
});

function setup() {
  // A long default staleTime proves that the fetch ignores fresh cached data.
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 60_000 } } });
  const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
  return { queryClient, wrapper };
}

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
});

describe('useFetchCurrentProducts', () => {
  it('loads the products from the server even when a fresh copy is cached', async () => {
    const { queryClient, wrapper } = setup();
    queryClient.setQueryData(queryKeys.products.list(''), [rice(100)]);
    vi.mocked(productService.listActive).mockResolvedValue([rice(120)]);
    const { result } = renderHook(() => useFetchCurrentProducts(), { wrapper });

    const products = await result.current();

    expect(products).toEqual([rice(120)]);
    expect(productService.listActive).toHaveBeenCalledTimes(1);
    expect(productService.listActive).toHaveBeenCalledWith();
  });

  it('stores the result in the unfiltered product list, so the product search shows the current prices', async () => {
    const { queryClient, wrapper } = setup();
    vi.mocked(productService.listActive).mockResolvedValueOnce([rice(100)]).mockResolvedValueOnce([rice(120)]);
    const search = renderHook(() => useActiveProducts(''), { wrapper });
    await waitFor(() => expect(search.result.current.data).toEqual([rice(100)]));
    const fetchCurrent = renderHook(() => useFetchCurrentProducts(), { wrapper }).result.current;

    await fetchCurrent();

    expect(queryClient.getQueryData(queryKeys.products.list(''))).toEqual([rice(120)]);
    await waitFor(() => expect(search.result.current.data).toEqual([rice(120)]));
  });

  it('passes a failure to the caller', async () => {
    const { wrapper } = setup();
    const failure = new Error('Network error');
    vi.mocked(productService.listActive).mockRejectedValue(failure);
    const { result } = renderHook(() => useFetchCurrentProducts(), { wrapper });

    await expect(result.current()).rejects.toBe(failure);
  });
});
