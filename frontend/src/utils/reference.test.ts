import { describe, expect, it } from 'vitest';
import { customerRef, friendlyNotificationMessage, paymentRef, saleRef } from '@/utils/reference';

describe('reference numbers', () => {
  it('pads ids to four digits with a prefix', () => {
    expect(saleRef(1)).toBe('SALE-0001');
    expect(saleRef(573)).toBe('SALE-0573');
    expect(paymentRef(12)).toBe('PAY-0012');
    expect(customerRef(7)).toBe('CUST-0007');
  });

  it('grows beyond four digits without truncating', () => {
    expect(saleRef(12345)).toBe('SALE-12345');
  });

  it('is stable and unique per id', () => {
    expect(saleRef(42)).toBe(saleRef(42));
    expect(new Set([1, 2, 3, 10, 100].map(saleRef)).size).toBe(5);
  });
});

describe('friendlyNotificationMessage', () => {
  it('uses reference numbers and the customer point of view', () => {
    expect(friendlyNotificationMessage('Payment of ₹400.00 (UPI) received on 21 Dec 2026. Outstanding balance: ₹212.25.')).toBe(
      'Your payment of ₹400.00 (UPI) recorded on 21 Dec 2026. Outstanding balance: ₹212.25.',
    );
    expect(friendlyNotificationMessage('Credit purchase #573 of ₹260.00 recorded on 21 Dec 2026. Due by 28 Dec 2026. Outstanding balance: ₹260.00.')).toBe(
      'Purchase SALE-0573 of ₹260.00 recorded on 21 Dec 2026. Due by 28 Dec 2026. Outstanding balance: ₹260.00.',
    );
    expect(friendlyNotificationMessage('Overdue: ₹260.00 for purchase #5 was due on 14 Dec 2026.')).toBe('Overdue: ₹260.00 for SALE-0005 was due on 14 Dec 2026.');
    expect(friendlyNotificationMessage('Reminder: ₹80.00 for purchase #9 is due today.')).toBe('Reminder: ₹80.00 for SALE-0009 is due today.');
  });

  it('shows rupee amounts and readable dates for the plain server format', () => {
    expect(friendlyNotificationMessage('Payment of 300.00 (UPI) received on 2026-12-25. Outstanding balance: 715.00.')).toBe(
      'Your payment of ₹300.00 (UPI) recorded on 25 Dec 2026. Outstanding balance: ₹715.00.',
    );
    expect(friendlyNotificationMessage('Credit purchase #2 of 340.00 recorded on 2026-12-25. Due by 2027-01-01. Outstanding balance: 1015.00.')).toBe(
      'Purchase SALE-0002 of ₹340.00 recorded on 25 Dec 2026. Due by 01 Jan 2027. Outstanding balance: ₹1,015.00.',
    );
    expect(friendlyNotificationMessage('Overdue: 675.00 for purchase #1 was due on 2026-12-22.')).toBe('Overdue: ₹675.00 for SALE-0001 was due on 22 Dec 2026.');
  });

  it('does not format amounts twice', () => {
    expect(friendlyNotificationMessage('Overdue: ₹675.00 for purchase #1 was due on 22 Dec 2026.')).toBe('Overdue: ₹675.00 for SALE-0001 was due on 22 Dec 2026.');
  });

  it('words corrections and reversals clearly and differently', () => {
    expect(
      friendlyNotificationMessage(
        'Credit purchase #5 was corrected by the shop: total changed from 5000.00 to 500.00. Due by 2027-01-03. Outstanding balance: 500.00.',
      ),
    ).toBe('Purchase SALE-0005 was corrected by the shop: total changed from ₹5,000.00 to ₹500.00. Due by 03 Jan 2027. Outstanding balance: ₹500.00.');
    expect(
      friendlyNotificationMessage('Payment #9 of 120.00 (UPI) recorded on 2026-12-20 was reversed by the shop. Outstanding balance: 150.00.'),
    ).toBe('Your payment PAY-0009 of ₹120.00 (UPI) recorded on 20 Dec 2026 was reversed by the shop. Outstanding balance: ₹150.00.');
  });

  it('leaves other text unchanged', () => {
    expect(friendlyNotificationMessage('Something else.')).toBe('Something else.');
  });
});
