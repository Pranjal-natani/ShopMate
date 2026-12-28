// @vitest-environment jsdom
import { QueryClient, QueryClientProvider, type QueryKey } from '@tanstack/react-query';
import { act, cleanup, renderHook } from '@testing-library/react';
import type { ReactNode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { useRecordPayment, useReversePayment } from '@/features/payments/hooks';
import { useCorrectSale, useCreateSale } from '@/features/sales/hooks';
import { invalidateFinancialQueries, queryKeys } from '@/hooks/queryKeys';
import { paymentService } from '@/services/paymentService';
import { salesService } from '@/services/salesService';
import type { RecordedPaymentResponse, RecordedSaleResponse, ReversedPaymentResponse, SaleCorrectionResultResponse } from '@/types/api';

vi.mock('@/services/salesService', () => ({ salesService: { create: vi.fn(), correct: vi.fn() } }));
vi.mock('@/services/paymentService', () => ({ paymentService: { record: vi.fn(), reverse: vi.fn() } }));

const FINANCIAL: QueryKey[] = [
  queryKeys.sales.detail(5),
  queryKeys.sales.list({ customerId: 1 }),
  queryKeys.customers.detail(1),
  queryKeys.customers.ledger(1),
  ['reports', 'details', { from: '2026-12-01', to: '2026-12-31' }],
];
const UNRELATED: QueryKey[] = [queryKeys.products.list(''), queryKeys.notifications.list(false), queryKeys.shop, queryKeys.staff.all];

function seededClient(): QueryClient {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  for (const key of [...FINANCIAL, ...UNRELATED]) queryClient.setQueryData(key, { seeded: true });
  return queryClient;
}

const isInvalidated = (queryClient: QueryClient, key: QueryKey) => queryClient.getQueryState(key)?.isInvalidated === true;

function expectOnlyFinancialQueriesInvalidated(queryClient: QueryClient) {
  for (const key of FINANCIAL) expect(isInvalidated(queryClient, key), JSON.stringify(key)).toBe(true);
  for (const key of UNRELATED) expect(isInvalidated(queryClient, key), JSON.stringify(key)).toBe(false);
}

function wrapperFor(queryClient: QueryClient) {
  return ({ children }: { children: ReactNode }) => <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
}

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
});

describe('invalidateFinancialQueries', () => {
  it('invalidates sales, customers and reports only', () => {
    const queryClient = seededClient();

    invalidateFinancialQueries(queryClient);

    expectOnlyFinancialQueriesInvalidated(queryClient);
  });
});

describe('financial mutations', () => {
  const saleRequest = { request: { customerId: 1, items: [{ productId: 3, quantity: 1 }] }, idempotencyKey: 'key-1' };
  const paymentRequest = { request: { customerId: 1, amount: 100, method: 'CASH' as const }, idempotencyKey: 'key-2' };
  const correctionRequest = { expectedCorrectionCount: 0, reason: 'Fix', items: [{ productId: 3, quantity: 5 }] };

  const recordedSale: RecordedSaleResponse = {
    saleId: 41,
    customerId: 1,
    saleDate: '2026-12-27',
    dueDate: '2027-01-03',
    totalAmount: 100,
    status: 'UNPAID',
    items: [],
    customerOutstanding: 100,
    customerAvailableCredit: 900,
  };
  const recordedPayment: RecordedPaymentResponse = {
    paymentId: 9,
    customerId: 1,
    amount: 100,
    method: 'CASH',
    paymentDate: '2026-12-27',
    outstandingAfterPayment: 0,
    allocations: [{ saleId: 41, amount: 100 }],
    message: 'Payment recorded successfully',
  };
  const reversedPayment: ReversedPaymentResponse = {
    paymentId: 9,
    customerId: 1,
    amount: 100,
    method: 'CASH',
    paymentDate: '2026-12-27',
    reversedAt: '2026-12-27T10:00:00Z',
    reversalReason: 'Wrong amount',
    outstandingAfterReversal: 100,
    restoredAllocations: [{ saleId: 41, amount: 100, saleStatus: 'UNPAID', saleOutstanding: 100 }],
    message: 'Payment reversed successfully',
  };
  const correctionResult: SaleCorrectionResultResponse = {
    correctionId: 1,
    previousTotal: 100,
    newTotal: 500,
    customerOutstanding: 500,
    customerAvailableCredit: 500,
    sale: {
      saleId: 5,
      customerId: 1,
      saleDate: '2026-12-27',
      dueDate: '2027-01-03',
      totalAmount: 500,
      paidAmount: 0,
      outstandingAmount: 500,
      status: 'UNPAID',
      isOverdue: false,
      correctionCount: 1,
      items: [],
      allocations: [],
    },
    message: 'Sale corrected successfully',
  };

  const cases = [
    {
      name: 'recording a sale',
      succeed: () => vi.mocked(salesService.create).mockResolvedValue({ sale: recordedSale, replayed: false }),
      fail: (error: Error) => vi.mocked(salesService.create).mockRejectedValue(error),
      run: async (queryClient: QueryClient) => {
        const { result } = renderHook(() => useCreateSale(), { wrapper: wrapperFor(queryClient) });
        await act(() => result.current.mutateAsync(saleRequest));
      },
    },
    {
      name: 'correcting a sale',
      succeed: () => vi.mocked(salesService.correct).mockResolvedValue(correctionResult),
      fail: (error: Error) => vi.mocked(salesService.correct).mockRejectedValue(error),
      run: async (queryClient: QueryClient) => {
        const { result } = renderHook(() => useCorrectSale(5), { wrapper: wrapperFor(queryClient) });
        await act(() => result.current.mutateAsync(correctionRequest));
      },
    },
    {
      name: 'recording a payment',
      succeed: () => vi.mocked(paymentService.record).mockResolvedValue({ payment: recordedPayment, replayed: false }),
      fail: (error: Error) => vi.mocked(paymentService.record).mockRejectedValue(error),
      run: async (queryClient: QueryClient) => {
        const { result } = renderHook(() => useRecordPayment(), { wrapper: wrapperFor(queryClient) });
        await act(() => result.current.mutateAsync(paymentRequest));
      },
    },
    {
      name: 'reversing a payment',
      succeed: () => vi.mocked(paymentService.reverse).mockResolvedValue(reversedPayment),
      fail: (error: Error) => vi.mocked(paymentService.reverse).mockRejectedValue(error),
      run: async (queryClient: QueryClient) => {
        const { result } = renderHook(() => useReversePayment(), { wrapper: wrapperFor(queryClient) });
        await act(() => result.current.mutateAsync({ paymentId: 9, reason: 'Wrong amount' }));
      },
    },
  ];

  it.each(cases)('refreshes the financial queries after $name succeeds', async ({ succeed, run }) => {
    const queryClient = seededClient();
    succeed();

    await run(queryClient);

    expectOnlyFinancialQueriesInvalidated(queryClient);
  });

  it.each(cases)('also refreshes the financial queries when $name fails', async ({ fail, run }) => {
    const queryClient = seededClient();
    fail(new Error('Conflict'));

    await expect(run(queryClient)).rejects.toThrow('Conflict');

    expectOnlyFinancialQueriesInvalidated(queryClient);
  });
});
