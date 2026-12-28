import { amountError, centsToNumber, numberToCents, toScaled } from '@/utils/decimal';
import { formatMoney } from '@/utils/format';

/** Sum of payments that still count: reversed payments are listed for traceability but never added up. */
export function validPaymentsTotal(payments: { amount: number; isReversed: boolean }[]): number {
  return centsToNumber(payments.filter((payment) => !payment.isReversed).reduce((sum, payment) => sum + numberToCents(payment.amount), 0n));
}

/**
 * Validation message for a typed payment amount, checked against the customer's latest outstanding balance (never the
 * credit limit), or null when it can be submitted. The server checks again inside its transaction; this only gives
 * immediate feedback.
 */
export function paymentAmountError(input: string, outstanding: number): string | null {
  const owed = numberToCents(outstanding);
  if (owed <= 0n) return 'This customer has no outstanding balance.';
  const basic = amountError(input);
  if (basic) return basic;
  if (toScaled(input.trim(), 2) > owed) return `The amount cannot be more than the outstanding balance of ${formatMoney(outstanding)}.`;
  return null;
}
