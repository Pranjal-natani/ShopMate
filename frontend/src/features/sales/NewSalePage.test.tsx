// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react';
import userEvent, { type UserEvent } from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import NewSalePage from '@/features/sales/NewSalePage';
import { customerService } from '@/services/customerService';
import { productService } from '@/services/productService';
import { salesService } from '@/services/salesService';
import { shopService } from '@/services/shopService';
import { TestProviders } from '@/test/TestProviders';
import type { CustomerResponse, ProductResponse, RecordedSaleResponse } from '@/types/api';
import { ApiError } from '@/utils/errors';

vi.mock('@/services/customerService', () => ({ customerService: { get: vi.fn(), search: vi.fn() } }));
vi.mock('@/services/productService', () => ({ productService: { listActive: vi.fn() } }));
vi.mock('@/services/salesService', () => ({ salesService: { create: vi.fn() } }));
vi.mock('@/services/shopService', () => ({ shopService: { getShop: vi.fn() } }));

function customer(availableCredit: number): CustomerResponse {
  return {
    customerId: 1,
    name: 'Asha Patel',
    phone: '9876500001',
    creditLimit: availableCredit,
    outstanding: 0,
    availableCredit,
    status: 'ACTIVE',
    hasLoginAccount: true,
    createdAt: '2026-12-01T00:00:00Z',
  };
}

function rice(sellingPrice: number): ProductResponse {
  return { productId: 3, name: 'Basmati Rice', unit: 'KG', sellingPrice, isActive: true, createdAt: '2026-12-01T00:00:00Z', updatedAt: null };
}

const recordedSale: RecordedSaleResponse = {
  saleId: 41,
  customerId: 1,
  saleDate: '2026-12-27',
  dueDate: '2027-01-03',
  totalAmount: 150,
  status: 'UNPAID',
  items: [{ productId: 3, productName: 'Basmati Rice', unit: 'KG', unitPrice: 100, quantity: 1.5, lineTotal: 150 }],
  customerOutstanding: 150,
  customerAvailableCredit: 9850,
};

function openPage() {
  render(
    <TestProviders route="/shop/sales/new?customerId=1">
      <Routes>
        <Route path="/shop/sales/new" element={<NewSalePage basePath="/shop" />} />
        <Route path="/shop/sales/:saleId" element={<p>Sale detail page</p>} />
      </Routes>
    </TestProviders>,
  );
}

const quantityField = () => screen.getByLabelText<HTMLInputElement>('Quantity of Basmati Rice');
const recordButton = () => screen.getByRole<HTMLButtonElement>('button', { name: 'Record sale' });

/** Opens the page, waits for the customer, adds the rice and steps it from 1 kg to 1.5 kg. */
async function addRiceAndStepUp(user: UserEvent) {
  openPage();
  await screen.findByRole('button', { name: 'Change customer' }); // the selected customer has loaded
  await user.click(await screen.findByRole('button', { name: 'Add Basmati Rice' }));
  await user.click(screen.getByRole('button', { name: 'Increase Basmati Rice' }));
}

beforeEach(() => {
  vi.mocked(customerService.get).mockResolvedValue(customer(10000));
  vi.mocked(productService.listActive).mockResolvedValue([rice(100)]);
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

describe('NewSalePage', () => {
  it('steps a quantity by the unit step and updates the line and sale totals', async () => {
    const user = userEvent.setup();
    await addRiceAndStepUp(user);

    expect(quantityField().value).toBe('1.5');
    expect(screen.getAllByText('₹150.00').length).toBeGreaterThanOrEqual(2); // line total and sale total
    expect(screen.getByRole('button', { name: 'Add Basmati Rice' }).textContent).toBe('Added');

    await user.click(screen.getByRole('button', { name: 'Decrease Basmati Rice' }));
    await user.click(screen.getByRole('button', { name: 'Decrease Basmati Rice' }));

    expect(quantityField().value).toBe('0.5'); // never below one step
    expect(screen.getAllByText('₹50.00').length).toBeGreaterThanOrEqual(2);
    expect(recordButton().disabled).toBe(false);
  });

  it('blocks a quantity with more than 3 decimal places', async () => {
    const user = userEvent.setup();
    await addRiceAndStepUp(user);

    await user.clear(quantityField());
    await user.type(quantityField(), '1.2345');

    expect(screen.getByText('Use at most 3 decimal places.')).toBeTruthy();
    expect(recordButton().disabled).toBe(true);
  });

  it('blocks a sale above the available credit', async () => {
    const user = userEvent.setup();
    vi.mocked(customerService.get).mockResolvedValue(customer(100));

    await addRiceAndStepUp(user);

    expect(screen.getByText('Not enough credit available')).toBeTruthy();
    expect(recordButton().disabled).toBe(true);
  });

  it('records the sale after confirming the current prices and opens the recorded sale', async () => {
    const user = userEvent.setup();
    vi.mocked(salesService.create).mockResolvedValue({ sale: recordedSale, replayed: false });
    await addRiceAndStepUp(user);
    const productCallsBefore = vi.mocked(productService.listActive).mock.calls.length;

    await user.click(recordButton());

    expect(await screen.findByText('Sale detail page')).toBeTruthy();
    expect(vi.mocked(productService.listActive).mock.calls.length).toBe(productCallsBefore + 1); // fresh price check
    expect(salesService.create).toHaveBeenCalledWith({ customerId: 1, items: [{ productId: 3, quantity: 1.5 }] }, expect.any(String));
  });

  it('stops and explains when a price changed since the product was added', async () => {
    const user = userEvent.setup();
    vi.mocked(productService.listActive).mockResolvedValueOnce([rice(100)]).mockResolvedValue([rice(120)]);
    await addRiceAndStepUp(user);

    await user.click(recordButton());

    expect(await screen.findByText(/Prices changed for Basmati Rice\. Check the updated total, then record the sale\./)).toBeTruthy();
    expect(screen.getAllByText('₹180.00').length).toBeGreaterThanOrEqual(1); // 1.5 kg at the new price
    expect(salesService.create).not.toHaveBeenCalled();
  });

  it('keeps the same Idempotency-Key when an uncertain sale is retried', async () => {
    const user = userEvent.setup();
    vi.mocked(salesService.create)
      .mockRejectedValueOnce(new ApiError(503, 'Service unavailable', { status: 503 }))
      .mockResolvedValueOnce({ sale: recordedSale, replayed: false });
    await addRiceAndStepUp(user);

    await user.click(recordButton());
    expect(await screen.findByText('We could not confirm whether the sale was recorded')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: /retry safely/i }));

    expect(await screen.findByText('Sale detail page')).toBeTruthy();
    const [first, retry] = vi.mocked(salesService.create).mock.calls;
    expect(retry).toEqual(first);
  });
});
