import { describe, expect, it } from 'vitest';
import { readSaleNavigationState, type SaleNavigationState } from '@/features/sales/navigationState';
import type { RecordedSaleResponse, SaleCorrectionResultResponse, SaleDetailResponse } from '@/types/api';

const recorded: RecordedSaleResponse = {
  saleId: 41,
  customerId: 1,
  saleDate: '2026-12-27',
  dueDate: '2027-01-03',
  totalAmount: 150,
  status: 'UNPAID',
  items: [],
  customerOutstanding: 150,
  customerAvailableCredit: 9850,
};

const correctedSale: SaleDetailResponse = {
  saleId: 41,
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
};

const corrected: SaleCorrectionResultResponse = {
  correctionId: 7,
  previousTotal: 5000,
  newTotal: 500,
  customerOutstanding: 500,
  customerAvailableCredit: 9500,
  sale: correctedSale,
  message: 'Sale corrected successfully',
};

const nothing = { recorded: null, replayed: false, corrected: null };

describe('readSaleNavigationState', () => {
  it('confirms a sale that was just recorded', () => {
    const state: SaleNavigationState = { recorded, replayed: false };

    expect(readSaleNavigationState(state, 41)).toEqual({ recorded, replayed: false, corrected: null });
  });

  it('reports a replayed recording', () => {
    expect(readSaleNavigationState({ recorded, replayed: true } satisfies SaleNavigationState, 41).replayed).toBe(true);
  });

  it('confirms a sale that was just corrected', () => {
    const state: SaleNavigationState = { corrected };

    expect(readSaleNavigationState(state, 41)).toEqual({ recorded: null, replayed: false, corrected });
  });

  it.each([
    ['no state', undefined],
    ['null', null],
    ['a string', 'recorded'],
    ['a number', 41],
    ['an array', [recorded]],
    ['an empty object', {}],
    ['state of another page', { from: '/shop/sales' }],
  ])('confirms nothing for %s', (_case, state) => {
    expect(readSaleNavigationState(state, 41)).toEqual(nothing);
  });

  it('ignores a result that belongs to another sale', () => {
    expect(readSaleNavigationState({ recorded, replayed: true }, 42)).toEqual(nothing);
    expect(readSaleNavigationState({ corrected }, 42)).toEqual(nothing);
  });

  it('ignores a malformed recorded sale', () => {
    const withoutTotal: Partial<RecordedSaleResponse> = { ...recorded };
    delete withoutTotal.totalAmount;

    expect(readSaleNavigationState({ recorded: withoutTotal, replayed: false }, 41)).toEqual(nothing);
    expect(readSaleNavigationState({ recorded: { ...recorded, saleId: '41' } }, 41)).toEqual(nothing);
    expect(readSaleNavigationState({ recorded: { ...recorded, dueDate: null } }, 41)).toEqual(nothing);
    expect(readSaleNavigationState({ recorded: 'SALE-0041' }, 41)).toEqual(nothing);
  });

  it('ignores a malformed correction result', () => {
    expect(readSaleNavigationState({ corrected: { ...corrected, sale: undefined } }, 41)).toEqual(nothing);
    expect(readSaleNavigationState({ corrected: { ...corrected, newTotal: '500' } }, 41)).toEqual(nothing);
  });

  it('treats only a boolean true as replayed, and never without a recorded sale', () => {
    expect(readSaleNavigationState({ recorded, replayed: 'yes' }, 41).replayed).toBe(false);
    expect(readSaleNavigationState({ replayed: true }, 41)).toEqual(nothing);
  });
});
