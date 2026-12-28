import { describe, expect, it } from 'vitest';
import { amountError, centsToNumber, lineTotalCents, numberToCents, quantityError, toScaled } from '@/utils/decimal';

describe('toScaled', () => {
  it('scales plain decimals exactly', () => {
    expect(toScaled('1.5', 3)).toBe(1500n);
    expect(toScaled('0.001', 3)).toBe(1n);
    expect(toScaled('12', 2)).toBe(1200n);
  });

  it('rejects more decimals than allowed and non-decimal text', () => {
    expect(() => toScaled('1.2345', 3)).toThrow(RangeError);
    expect(() => toScaled('1e3', 3)).toThrow(RangeError);
    expect(() => toScaled('-1', 3)).toThrow(RangeError);
  });
});

describe('lineTotalCents (preview of the backend rounding)', () => {
  it('multiplies decimal quantities by the unit price', () => {
    expect(lineTotalCents('1.5', 80)).toBe(12000n); // 1.5 kg x 80.00
    expect(lineTotalCents('2.5', 64.5)).toBe(16125n); // 2.5 L x 64.50
    expect(lineTotalCents('3', 10.1)).toBe(3030n);
  });

  it('rounds half away from zero to 2 decimals', () => {
    expect(lineTotalCents('0.125', 1)).toBe(13n); // 0.125 -> 0.13
    expect(lineTotalCents('0.333', 0.15)).toBe(5n); // 0.04995 -> 0.05
    expect(lineTotalCents('0.001', 4.99)).toBe(0n); // 0.00499 -> 0.00
  });

  it('avoids binary floating point errors', () => {
    // 0.1 x 3 in floating point is 0.30000000000000004.
    expect(lineTotalCents('3', 0.1)).toBe(30n);
    expect(lineTotalCents('1.005', 100)).toBe(10050n);
  });

  it('returns null for invalid quantities', () => {
    expect(lineTotalCents('abc', 10)).toBeNull();
    expect(lineTotalCents('1.2345', 10)).toBeNull();
  });

  it('handles large values without precision loss', () => {
    expect(lineTotalCents('1000000', 9999999999.99)).toBe(999999999999000000n);
  });
});

describe('quantityError', () => {
  it('accepts decimal quantities for weight and volume units', () => {
    expect(quantityError('1.5', 'KG')).toBeNull();
    expect(quantityError('2.5', 'LITRE')).toBeNull();
    expect(quantityError('750', 'GRAM')).toBeNull();
    expect(quantityError('0.125', 'KG')).toBeNull();
  });

  it('requires whole numbers for pieces and packets', () => {
    expect(quantityError('2', 'PIECE')).toBeNull();
    expect(quantityError('2.0', 'PACKET')).toBeNull();
    expect(quantityError('1.5', 'PIECE')).toMatch(/whole numbers/);
    expect(quantityError('0.5', 'PACKET')).toMatch(/whole numbers/);
  });

  it('enforces the documented limits', () => {
    expect(quantityError('', 'KG')).toMatch(/Enter a quantity/);
    expect(quantityError('0', 'KG')).toMatch(/greater than 0/);
    expect(quantityError('1.2345', 'KG')).toMatch(/3 decimal/);
    expect(quantityError('1000000', 'KG')).toBeNull();
    expect(quantityError('1000000.001', 'KG')).toMatch(/1,000,000/);
    expect(quantityError('-1', 'KG')).toMatch(/number/);
  });
});

describe('amountError', () => {
  it('accepts positive amounts with up to 2 decimals', () => {
    expect(amountError('250')).toBeNull();
    expect(amountError('99.50')).toBeNull();
    expect(amountError('0.01')).toBeNull();
  });

  it('rejects zero, extra decimals and oversized values', () => {
    expect(amountError('0')).toMatch(/greater than 0/);
    expect(amountError('0', { allowZero: true })).toBeNull();
    expect(amountError('1.005')).toMatch(/2 decimal/);
    expect(amountError('10000000000')).toMatch(/at most/);
    expect(amountError('12,50')).toMatch(/amount such as/);
  });
});

describe('cents conversion', () => {
  it('round-trips API numbers', () => {
    expect(numberToCents(1234.56)).toBe(123456n);
    expect(numberToCents(-5.5)).toBe(-550n);
    expect(centsToNumber(123456n)).toBe(1234.56);
  });
});
