// @vitest-environment jsdom
import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent, { type UserEvent } from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import RecordPaymentPage from '@/features/payments/RecordPaymentPage';
import { customerService } from '@/services/customerService';
import { paymentService } from '@/services/paymentService';
import { shopService } from '@/services/shopService';
import { TestProviders } from '@/test/TestProviders';
import type { CustomerResponse, RecordedPaymentResponse } from '@/types/api';
import { todayIn } from '@/utils/dates';
import { ApiError } from '@/utils/errors';

vi.mock('@/services/customerService', () => ({ customerService: { get: vi.fn(), search: vi.fn() } }));
vi.mock('@/services/paymentService', () => ({ paymentService: { record: vi.fn() } }));
vi.mock('@/services/shopService', () => ({ shopService: { getShop: vi.fn() } }));

const today = todayIn('Asia/Kolkata');

function customer(outstanding: number): CustomerResponse {
  return {
    customerId: 1,
    name: 'Asha Patel',
    phone: '9876500001',
    creditLimit: 10000,
    outstanding,
    availableCredit: 10000 - outstanding,
    status: 'ACTIVE',
    hasLoginAccount: true,
    createdAt: '2026-12-01T00:00:00Z',
  };
}

function recorded(amount: number): RecordedPaymentResponse {
  return {
    paymentId: 9,
    customerId: 1,
    amount,
    method: 'CASH',
    paymentDate: today,
    outstandingAfterPayment: 500 - amount,
    allocations: [{ saleId: 7, amount }],
    message: 'Payment recorded successfully',
  };
}

async function openPage(): Promise<HTMLElement> {
  render(
    <TestProviders route="/shop/payments/new?customerId=1">
      <RecordPaymentPage />
    </TestProviders>,
  );
  return screen.findByLabelText(/amount received/i);
}

const reviewButton = () => screen.getByRole<HTMLButtonElement>('button', { name: 'Review payment' });

async function reviewPayment(user: UserEvent, amount: string): Promise<HTMLElement> {
  await user.type(await openPage(), amount);
  await user.click(reviewButton());
  return screen.findByRole('dialog', { name: 'Confirm payment' });
}

async function confirmPayment(user: UserEvent, dialog: HTMLElement) {
  await user.click(within(dialog).getByRole('button', { name: 'Record payment' }));
}

beforeEach(() => {
  vi.mocked(customerService.get).mockResolvedValue(customer(500));
  vi.mocked(shopService.getShop).mockResolvedValue({
    shopId: 1,
    name: 'Test Grocery',
    address: null,
    phone: null,
    timeZone: 'Asia/Kolkata',
    initializedAt: '2026-12-01T00:00:00Z',
    initializedOn: '2026-12-01',
  });
});

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
});

describe('RecordPaymentPage', () => {
  it('blocks an amount above the outstanding balance before review', async () => {
    const user = userEvent.setup();
    const amount = await openPage();

    await user.type(amount, '600');

    expect(screen.getByText(/cannot be more than the outstanding balance of ₹500\.00/)).toBeTruthy();
    expect(reviewButton().disabled).toBe(true);

    await user.clear(amount);
    await user.type(amount, '500');
    expect(reviewButton().disabled).toBe(false);
  });

  it('checks the amount again against the latest balance when reviewing', async () => {
    const user = userEvent.setup();
    vi.mocked(customerService.get).mockResolvedValueOnce(customer(500)).mockResolvedValue(customer(150));

    await user.type(await openPage(), '200');
    await user.click(reviewButton());

    expect(await screen.findByText(/cannot be more than the outstanding balance of ₹150\.00/)).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(paymentService.record).not.toHaveBeenCalled();
  });

  it('shows the payment for confirmation and records it only after confirming', async () => {
    const user = userEvent.setup();
    vi.mocked(paymentService.record).mockResolvedValue({ payment: recorded(200), replayed: false });

    const dialog = await reviewPayment(user, '200');

    expect(within(dialog).getByText('Asha Patel')).toBeTruthy();
    expect(within(dialog).getByText('₹200.00')).toBeTruthy();
    expect(within(dialog).getByText('Cash')).toBeTruthy();
    expect(within(dialog).getByText('₹500.00')).toBeTruthy(); // outstanding before
    expect(paymentService.record).not.toHaveBeenCalled();

    await confirmPayment(user, dialog);

    expect(paymentService.record).toHaveBeenCalledTimes(1);
    expect(paymentService.record).toHaveBeenCalledWith({ customerId: 1, amount: 200, method: 'CASH', paymentDate: today }, expect.any(String));
  });

  it('shows the receipt after recording and can start another payment', async () => {
    const user = userEvent.setup();
    vi.mocked(paymentService.record).mockResolvedValue({ payment: recorded(200), replayed: false });

    await confirmPayment(user, await reviewPayment(user, '200'));

    expect(await screen.findByRole('heading', { name: 'Payment recorded' })).toBeTruthy();
    expect(screen.getByText('Payment recorded successfully')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'SALE-0007' }).getAttribute('href')).toBe('/shop/sales/7');
    expect(screen.getByText('₹300.00')).toBeTruthy(); // outstanding after

    await user.click(screen.getByRole('button', { name: 'Record another payment' }));

    expect(screen.getByRole('heading', { name: 'Record payment' })).toBeTruthy();
    expect(screen.getByText('Choose a customer first.')).toBeTruthy();
  });

  it('keeps the same Idempotency-Key when an uncertain payment is retried', async () => {
    const user = userEvent.setup();
    vi.mocked(paymentService.record)
      .mockRejectedValueOnce(new ApiError(0, 'Cannot reach the ShopMate server. Check that the backend is running.', null))
      .mockResolvedValueOnce({ payment: recorded(200), replayed: false });

    await confirmPayment(user, await reviewPayment(user, '200'));

    expect(await screen.findByText('We could not confirm whether the payment was recorded')).toBeTruthy();
    expect(screen.getByText(/Cannot reach the ShopMate server/)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: /retry safely/i }));

    expect(await screen.findByRole('heading', { name: 'Payment recorded' })).toBeTruthy();
    const [first, retry] = vi.mocked(paymentService.record).mock.calls;
    expect(retry).toEqual(first);
  });

  it('reports an earlier payment with the same key as already recorded and offers no retry', async () => {
    const user = userEvent.setup();
    const detail = 'This Idempotency-Key was already used for a different request. Use a new key for a new transaction.';
    vi.mocked(paymentService.record).mockRejectedValue(new ApiError(409, detail, { status: 409, detail }));

    await confirmPayment(user, await reviewPayment(user, '200'));

    expect(await screen.findByText('Your earlier payment was already recorded')).toBeTruthy();
    expect(screen.queryByRole('button', { name: /retry safely/i })).toBeNull();
  });

  it('shows a rejected payment next to the amount and sends the corrected payment with a new key', async () => {
    const user = userEvent.setup();
    const detail = 'The payment of 200.00 exceeds the outstanding balance of 150.00.';
    vi.mocked(paymentService.record)
      .mockRejectedValueOnce(new ApiError(400, detail, { status: 400, detail }))
      .mockResolvedValueOnce({ payment: recorded(100), replayed: false });

    await confirmPayment(user, await reviewPayment(user, '200'));

    expect(await screen.findByText(detail)).toBeTruthy();
    expect(screen.queryByText('We could not confirm whether the payment was recorded')).toBeNull();

    const amount = screen.getByLabelText(/amount received/i);
    await user.clear(amount);
    await user.type(amount, '100');
    await user.click(reviewButton());
    await confirmPayment(user, await screen.findByRole('dialog', { name: 'Confirm payment' }));

    expect(await screen.findByRole('heading', { name: 'Payment recorded' })).toBeTruthy();
    const [[, firstKey], [secondRequest, secondKey]] = vi.mocked(paymentService.record).mock.calls;
    expect(secondRequest.amount).toBe(100);
    expect(secondKey).not.toBe(firstKey);
  });

  it('shows that nothing is outstanding instead of the payment form', async () => {
    vi.mocked(customerService.get).mockResolvedValue(customer(0));
    render(
      <TestProviders route="/shop/payments/new?customerId=1">
        <RecordPaymentPage />
      </TestProviders>,
    );

    expect(await screen.findByText('Nothing outstanding')).toBeTruthy();
    expect(screen.queryByLabelText(/amount received/i)).toBeNull();
  });
});
