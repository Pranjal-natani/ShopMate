import { describe, expect, it } from 'vitest';
import { paymentAmountError, validPaymentsTotal } from '@/utils/payments';

describe('paymentAmountError (outstanding balance 500.00)', () => {
  it.each(['300', '500', '500.00', '0.01', '499.99'])('accepts %s', (amount) => {
    expect(paymentAmountError(amount, 500)).toBeNull();
  });

  it.each([
    ['600', 'cannot be more than the outstanding balance of ₹500.00'],
    ['5000', 'cannot be more than the outstanding balance'],
    ['500.01', 'cannot be more than the outstanding balance'],
    ['0', 'greater than 0'],
    ['0.00', 'greater than 0'],
    ['-50', 'Enter an amount such as'],
    ['', 'Enter an amount'],
    ['12.345', 'at most 2 decimal places'],
    ['abc', 'Enter an amount such as'],
  ])('rejects %s', (amount, message) => {
    expect(paymentAmountError(amount, 500)).toContain(message);
  });

  it('uses the outstanding balance, never the credit limit', () => {
    // A customer with a large limit but only 120.00 outstanding cannot pay more than 120.00.
    expect(paymentAmountError('120', 120)).toBeNull();
    expect(paymentAmountError('120.01', 120)).toContain('₹120.00');
  });

  it('rejects any payment when nothing is outstanding', () => {
    expect(paymentAmountError('1', 0)).toBe('This customer has no outstanding balance.');
  });
});

describe('validPaymentsTotal', () => {
  it('adds up only payments that were not reversed, without floating point errors', () => {
    expect(
      validPaymentsTotal([
        { amount: 0.1, isReversed: false },
        { amount: 0.2, isReversed: false },
        { amount: 5000, isReversed: true },
      ]),
    ).toBe(0.3);
    expect(validPaymentsTotal([{ amount: 700, isReversed: true }])).toBe(0);
  });
});
