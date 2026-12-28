import { describe, expect, it } from 'vitest';
import {
  isUnchanged,
  previewCorrectionLine,
  reasonError,
  summarizeCorrection,
  toCorrectionRequest,
  type CorrectionLineDraft,
} from '@/utils/corrections';

const rice = (quantity: string, priceOverride = ''): CorrectionLineDraft => ({
  productId: 1,
  productName: 'Rice',
  unit: 'KG',
  quantity,
  basePrice: 100,
  priceOverride,
  original: { quantity: 50, unitPrice: 100, lineTotal: 5000 },
});

const summarize = (lines: CorrectionLineDraft[], overrides: Partial<Parameters<typeof summarizeCorrection>[0]> = {}) =>
  summarizeCorrection({
    previews: lines.map(previewCorrectionLine),
    originalTotal: 5000,
    paidAmount: 0,
    customerOutstanding: 5000,
    customerAvailableCredit: 5000,
    customerActive: true,
    ...overrides,
  });

describe('reasonError', () => {
  it('requires a reason and limits its length', () => {
    expect(reasonError('')).toContain('Enter the reason');
    expect(reasonError('   ')).toContain('Enter the reason');
    expect(reasonError('Entered 50 kg instead of 5 kg')).toBeNull();
    expect(reasonError('x'.repeat(500))).toBeNull();
    expect(reasonError('x'.repeat(501))).toContain('500 characters');
  });
});

describe('previewCorrectionLine', () => {
  it('keeps the original snapshot price unless a price correction is entered', () => {
    expect(previewCorrectionLine(rice('5'))).toEqual({ error: null, unitPrice: 100, lineTotalCents: 50000n });
    expect(previewCorrectionLine(rice('5', '90'))).toEqual({ error: null, unitPrice: 90, lineTotalCents: 45000n });
  });

  it('rounds line totals like the backend (half away from zero)', () => {
    expect(previewCorrectionLine({ ...rice('1.255'), basePrice: 45.5 }).lineTotalCents).toBe(5710n); // 57.1025 -> 57.10
    expect(previewCorrectionLine({ ...rice('0.005'), basePrice: 1 }).lineTotalCents).toBe(1n); // 0.005 -> 0.01
    expect(previewCorrectionLine({ ...rice('0.004'), basePrice: 1 }).lineTotalCents).toBeNull(); // rounds to 0.00
  });

  it('rejects invalid quantities and prices', () => {
    expect(previewCorrectionLine(rice('0')).error).toBeTruthy();
    expect(previewCorrectionLine(rice('-1')).error).toBeTruthy();
    expect(previewCorrectionLine(rice('1.2345')).error).toContain('3 decimal');
    expect(previewCorrectionLine({ ...rice('1.5'), unit: 'PIECE' }).error).toContain('whole numbers');
    expect(previewCorrectionLine(rice('5', '0')).error).toBeTruthy();
    expect(previewCorrectionLine(rice('5', '10.555')).error).toContain('2 decimal');
  });
});

describe('isUnchanged', () => {
  it('detects that nothing would change', () => {
    expect(isUnchanged([rice('50')], 1)).toBe(true);
    expect(isUnchanged([rice('50.000')], 1)).toBe(true);
    expect(isUnchanged([rice('50', '100')], 1)).toBe(true);
    expect(isUnchanged([rice('5')], 1)).toBe(false);
    expect(isUnchanged([rice('50', '99')], 1)).toBe(false);
    expect(isUnchanged([], 1)).toBe(false);
  });
});

describe('summarizeCorrection', () => {
  it('shows the new total and the effect on the customer balance', () => {
    expect(summarize([rice('5')])).toEqual({
      newTotal: 500,
      difference: -4500,
      saleOutstandingAfter: 500,
      customerOutstandingAfter: 500,
      availableCreditAfter: 9500,
      problem: null,
    });
  });

  it('never allows a total below the amount already paid', () => {
    expect(summarize([rice('5')], { paidAmount: 600 }).problem).toContain('₹600.00 already paid');
    expect(summarize([rice('6')], { paidAmount: 600 }).problem).toBeNull();
  });

  it('allows an increase only for an active customer with enough available credit', () => {
    expect(summarize([rice('55')], { customerAvailableCredit: 500 }).problem).toBeNull();
    expect(summarize([rice('56')], { customerAvailableCredit: 500 }).problem).toContain('more than the customer');
    expect(summarize([rice('51')], { customerActive: false }).problem).toContain('blocked or inactive');
    expect(summarize([rice('5')], { customerActive: false }).problem).toBeNull();
  });

  it('needs at least one valid line', () => {
    expect(summarize([]).problem).toContain('at least one product');
    expect(summarize([rice('0')]).problem).toContain('Fix the highlighted lines');
  });
});

describe('toCorrectionRequest', () => {
  const oil: CorrectionLineDraft = { productId: 2, productName: 'Oil', unit: 'LITRE', quantity: '1.5', basePrice: 200, priceOverride: '' };

  it('sends the expected correction count and the trimmed reason', () => {
    const request = toCorrectionRequest([rice('5')], '  Entered 50 kg instead of 5 kg \n', 3);

    expect(request.expectedCorrectionCount).toBe(3);
    expect(request.reason).toBe('Entered 50 kg instead of 5 kg');
  });

  it('sends quantities as numbers and keeps the line order, including added products', () => {
    expect(toCorrectionRequest([rice('1.250'), oil], 'Fix', 0).items).toEqual([
      { productId: 1, quantity: 1.25 },
      { productId: 2, quantity: 1.5 },
    ]);
  });

  it('sends a unit price only for an explicit price correction', () => {
    const items = toCorrectionRequest([rice('5', '90.50'), { ...oil, priceOverride: '   ' }], 'Fix', 0).items;

    expect(items[0]).toEqual({ productId: 1, quantity: 5, unitPrice: 90.5 });
    expect(items[1]).toEqual({ productId: 2, quantity: 1.5 });
    expect('unitPrice' in items[1]).toBe(false);
  });

  it('never sends names, units or the base price (the server uses its own snapshot or catalogue)', () => {
    const [item] = toCorrectionRequest([rice('5')], 'Fix', 0).items;

    expect(Object.keys(item).sort()).toEqual(['productId', 'quantity']);
  });
});
