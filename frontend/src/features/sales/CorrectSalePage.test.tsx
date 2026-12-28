// @vitest-environment jsdom
import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent, { type UserEvent } from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import CorrectSalePage from '@/features/sales/CorrectSalePage';
import { customerService } from '@/services/customerService';
import { productService } from '@/services/productService';
import { salesService } from '@/services/salesService';
import { TestProviders } from '@/test/TestProviders';
import type { CustomerResponse, ProductResponse, SaleCorrectionResultResponse, SaleDetailResponse } from '@/types/api';
import { ApiError } from '@/utils/errors';

vi.mock('@/services/customerService', () => ({ customerService: { get: vi.fn() } }));
vi.mock('@/services/productService', () => ({ productService: { listActive: vi.fn() } }));
vi.mock('@/services/salesService', () => ({ salesService: { get: vi.fn(), correct: vi.fn() } }));

/** Recorded by mistake: 50 kg of rice (₹5,000.00) instead of 5 kg. */
function sale(overrides: Partial<SaleDetailResponse> = {}): SaleDetailResponse {
  return {
    saleId: 5,
    customerId: 1,
    saleDate: '2026-12-25',
    dueDate: '2027-01-01',
    totalAmount: 5000,
    paidAmount: 0,
    outstandingAmount: 5000,
    status: 'UNPAID',
    isOverdue: false,
    correctionCount: 2,
    items: [{ productId: 3, productName: 'Basmati Rice', unit: 'KG', unitPrice: 100, quantity: 50, lineTotal: 5000 }],
    allocations: [],
    ...overrides,
  };
}

const customer: CustomerResponse = {
  customerId: 1,
  name: 'Asha Patel',
  phone: '9876500001',
  creditLimit: 10000,
  outstanding: 5000,
  availableCredit: 5000,
  status: 'ACTIVE',
  hasLoginAccount: true,
  createdAt: '2026-12-01T00:00:00Z',
};

const product = (productId: number, name: string, unit: ProductResponse['unit'], sellingPrice: number): ProductResponse => ({
  productId,
  name,
  unit,
  sellingPrice,
  isActive: true,
  createdAt: '2026-12-01T00:00:00Z',
  updatedAt: null,
});

const correctionResult: SaleCorrectionResultResponse = {
  correctionId: 1,
  previousTotal: 5000,
  newTotal: 680,
  customerOutstanding: 680,
  customerAvailableCredit: 9320,
  sale: sale({ totalAmount: 680, outstandingAmount: 680, correctionCount: 3 }),
  message: 'Sale corrected successfully',
};

async function openPage(): Promise<void> {
  render(
    <TestProviders route="/shop/sales/5/correct">
      <Routes>
        <Route path="/shop/sales/:saleId/correct" element={<CorrectSalePage basePath="/shop" />} />
        <Route path="/shop/sales/:saleId" element={<p>Sale detail page</p>} />
      </Routes>
    </TestProviders>,
  );
  await screen.findByLabelText('Quantity of Basmati Rice');
}

const reviewButton = () => screen.getByRole<HTMLButtonElement>('button', { name: 'Review correction' });

async function setQuantity(user: UserEvent, quantity: string) {
  const field = screen.getByLabelText('Quantity of Basmati Rice');
  await user.clear(field);
  await user.type(field, quantity);
}

beforeEach(() => {
  vi.mocked(salesService.get).mockResolvedValue(sale());
  vi.mocked(customerService.get).mockResolvedValue(customer);
  vi.mocked(productService.listActive).mockResolvedValue([product(3, 'Basmati Rice', 'KG', 120), product(4, 'Cooking Oil', 'LITRE', 200)]);
});

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
});

describe('CorrectSalePage', () => {
  it('enables review only after the sale changes and a reason is entered', async () => {
    const user = userEvent.setup();
    await openPage();

    expect(reviewButton().disabled).toBe(true);
    expect(screen.getByText('Change a quantity, price or product to correct the sale.')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'Decrease Basmati Rice' }));

    expect(screen.getByLabelText<HTMLInputElement>('Quantity of Basmati Rice').value).toBe('49.5');
    expect(screen.getAllByText('₹4,950.00').length).toBeGreaterThanOrEqual(1); // kept the original price of ₹100.00
    expect(reviewButton().disabled).toBe(true); // no reason yet

    await user.type(screen.getByLabelText(/reason for the correction/i), 'Weighed again');
    expect(reviewButton().disabled).toBe(false);
  });

  it('confirms and sends the expected correction count, the trimmed reason and the corrected items', async () => {
    const user = userEvent.setup();
    vi.mocked(salesService.correct).mockResolvedValue(correctionResult);
    await openPage();

    await setQuantity(user, '5');
    await user.click(await screen.findByRole('button', { name: 'Add Cooking Oil' }));
    await user.type(screen.getByLabelText('Price correction for Cooking Oil'), '180');
    await user.type(screen.getByLabelText(/reason for the correction/i), '  Entered 50 kg instead of 5 kg  ');
    await user.click(reviewButton());

    const dialog = await screen.findByRole('dialog', { name: 'Correct SALE-0005?' });
    expect(within(dialog).getByText('₹5,000.00 → ₹680.00')).toBeTruthy();
    expect(within(dialog).getByText('Entered 50 kg instead of 5 kg')).toBeTruthy();
    expect(salesService.correct).not.toHaveBeenCalled();

    await user.click(within(dialog).getByRole('button', { name: 'Correct sale' }));

    expect(await screen.findByText('Sale detail page')).toBeTruthy();
    expect(salesService.correct).toHaveBeenCalledWith(5, {
      expectedCorrectionCount: 2,
      reason: 'Entered 50 kg instead of 5 kg',
      items: [
        { productId: 3, quantity: 5 },
        { productId: 4, quantity: 1, unitPrice: 180 },
      ],
    });
  });

  it('blocks a corrected total below the amount already paid', async () => {
    const user = userEvent.setup();
    vi.mocked(salesService.get).mockResolvedValue(sale({ paidAmount: 600, outstandingAmount: 4400, status: 'PARTIALLY_PAID' }));
    await openPage();

    await setQuantity(user, '5');
    await user.type(screen.getByLabelText(/reason for the correction/i), 'Entered 50 kg instead of 5 kg');

    expect(screen.getByText(/cannot be less than the ₹600\.00 already paid/)).toBeTruthy();
    expect(reviewButton().disabled).toBe(true);
  });

  it('explains a conflict and reloads the sale', async () => {
    const user = userEvent.setup();
    const detail = 'This sale was changed after you opened it. Reload the sale and try again.';
    vi.mocked(salesService.correct).mockRejectedValue(new ApiError(409, detail, { status: 409, detail }));
    await openPage();
    const loadsBefore = vi.mocked(salesService.get).mock.calls.length;

    await setQuantity(user, '5');
    await user.type(screen.getByLabelText(/reason for the correction/i), 'Entered 50 kg instead of 5 kg');
    await user.click(reviewButton());
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Correct sale' }));

    expect(await screen.findByText('The sale was not corrected')).toBeTruthy();
    expect(screen.getByText(detail)).toBeTruthy();
    expect(screen.getByText(/The sale has been reloaded with its latest values/)).toBeTruthy();
    expect(vi.mocked(salesService.get).mock.calls.length).toBeGreaterThan(loadsBefore);
  });

  it('does not offer a correction for a fully paid sale', async () => {
    vi.mocked(salesService.get).mockResolvedValue(sale({ paidAmount: 5000, outstandingAmount: 0, status: 'PAID' }));
    render(
      <TestProviders route="/shop/sales/5/correct">
        <Routes>
          <Route path="/shop/sales/:saleId/correct" element={<CorrectSalePage basePath="/shop" />} />
        </Routes>
      </TestProviders>,
    );

    expect(await screen.findByText('This sale is fully paid')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Review correction' })).toBeNull();
  });
});
