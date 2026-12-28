import type { CorrectSaleRequest, MeasurementUnit } from '@/types/api';
import { amountError, centsToNumber, decimalPlaces, isPlainDecimal, lineTotalCents, numberToCents, quantityError, toScaled } from '@/utils/decimal';
import { formatMoney } from '@/utils/format';

/** Same limit as the API for correction and reversal reasons. */
export const MAX_REASON_LENGTH = 500;

/** Validation message for a mandatory correction or reversal reason, or null when it is acceptable. */
export function reasonError(text: string): string | null {
  const value = text.trim();
  if (value === '') return 'Enter the reason. It is kept in the history.';
  if (value.length > MAX_REASON_LENGTH) return `Keep the reason to at most ${MAX_REASON_LENGTH} characters.`;
  return null;
}

export interface CorrectionLineDraft {
  productId: number;
  productName: string;
  unit: MeasurementUnit;
  quantity: string;
  /** Price the line will be charged at if no override is entered (original snapshot or current catalogue price). */
  basePrice: number;
  /** Explicit price correction; empty means "keep basePrice". */
  priceOverride: string;
  /** The line's original values on the sale, when it was already on it. */
  original?: { quantity: number; unitPrice: number; lineTotal: number };
}

export interface CorrectionLinePreview {
  error: string | null;
  unitPrice: number | null;
  lineTotalCents: bigint | null;
}

/** Validates one line and previews its total exactly as the backend will calculate it. */
export function previewCorrectionLine(line: CorrectionLineDraft): CorrectionLinePreview {
  const quantityProblem = quantityError(line.quantity, line.unit);
  const override = line.priceOverride.trim();
  const priceProblem = override === '' ? null : amountError(override);
  if (quantityProblem || priceProblem) return { error: quantityProblem ?? priceProblem, unitPrice: null, lineTotalCents: null };

  const unitPrice = override === '' ? line.basePrice : Number(override);
  const total = lineTotalCents(line.quantity, unitPrice);
  if (total === null || total <= 0n) return { error: 'This line would total ₹0.00. Increase the quantity or price.', unitPrice, lineTotalCents: null };
  return { error: null, unitPrice, lineTotalCents: total };
}

/**
 * The correction request: the trimmed reason, every drafted line in order with its quantity as a number, and a
 * unitPrice only for lines with an explicit price correction (otherwise the server keeps the original price, or uses
 * the catalogue price for an added product). `expectedCorrectionCount` is the sale's correction count when it was loaded.
 */
export function toCorrectionRequest(lines: CorrectionLineDraft[], reason: string, expectedCorrectionCount: number): CorrectSaleRequest {
  return {
    expectedCorrectionCount,
    reason: reason.trim(),
    items: lines.map((line) => ({
      productId: line.productId,
      quantity: Number(line.quantity),
      ...(line.priceOverride.trim() !== '' ? { unitPrice: Number(line.priceOverride) } : {}),
    })),
  };
}

/** True when the drafted lines are exactly the sale's current lines (nothing to save). */
export function isUnchanged(lines: CorrectionLineDraft[], originalCount: number): boolean {
  if (lines.length !== originalCount) return false;
  return lines.every((line) => {
    if (!line.original) return false;
    const preview = previewCorrectionLine(line);
    if (preview.error || preview.unitPrice === null) return false;
    return sameQuantity(line.quantity, line.original.quantity) && preview.unitPrice === line.original.unitPrice;
  });
}

function sameQuantity(text: string, value: number): boolean {
  const trimmed = text.trim();
  if (!isPlainDecimal(trimmed) || decimalPlaces(trimmed) > 3) return false;
  return toScaled(trimmed, 3) === toScaled(value.toFixed(3), 3);
}

export interface CorrectionSummary {
  newTotal: number | null;
  difference: number | null;
  saleOutstandingAfter: number | null;
  customerOutstandingAfter: number | null;
  availableCreditAfter: number | null;
  /** Why the correction cannot be saved (same rules as the server), or null. */
  problem: string | null;
}

/**
 * Preview of a correction's effect, mirroring the server's rules: the new total must cover what was already paid, and an
 * increase needs an active customer with enough available credit. The server checks everything again in its transaction.
 */
export function summarizeCorrection(input: {
  previews: CorrectionLinePreview[];
  originalTotal: number;
  paidAmount: number;
  customerOutstanding: number;
  customerAvailableCredit: number;
  customerActive: boolean;
}): CorrectionSummary {
  const empty = { newTotal: null, difference: null, saleOutstandingAfter: null, customerOutstandingAfter: null, availableCreditAfter: null };
  if (input.previews.length === 0) return { ...empty, problem: 'A sale needs at least one product.' };
  if (input.previews.some((preview) => preview.lineTotalCents === null)) return { ...empty, problem: 'Fix the highlighted lines first.' };

  const totalCents = input.previews.reduce((sum, preview) => sum + (preview.lineTotalCents ?? 0n), 0n);
  const differenceCents = totalCents - numberToCents(input.originalTotal);
  const paidCents = numberToCents(input.paidAmount);
  const result = {
    newTotal: centsToNumber(totalCents),
    difference: centsToNumber(differenceCents),
    saleOutstandingAfter: centsToNumber(totalCents - paidCents),
    customerOutstandingAfter: centsToNumber(numberToCents(input.customerOutstanding) + differenceCents),
    availableCreditAfter: centsToNumber(numberToCents(input.customerAvailableCredit) - differenceCents),
  };

  if (totalCents < paidCents) {
    return {
      ...result,
      problem: `The corrected total cannot be less than the ${formatMoney(input.paidAmount)} already paid. Reverse the payment first if the sale must be reduced further.`,
    };
  }
  if (differenceCents > 0n && !input.customerActive) {
    return { ...result, problem: 'This customer is blocked or inactive, so the sale total can only be reduced.' };
  }
  if (differenceCents > 0n && differenceCents > numberToCents(input.customerAvailableCredit)) {
    return {
      ...result,
      problem: `The correction adds ${formatMoney(centsToNumber(differenceCents))}, more than the customer's available credit of ${formatMoney(input.customerAvailableCredit)}.`,
    };
  }
  return { ...result, problem: null };
}
