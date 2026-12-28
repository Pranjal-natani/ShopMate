import type { MeasurementUnit } from '@/types/api';

// Exact decimal helpers. Amounts and quantities are handled as scaled integers (BigInt) so that previews
// never suffer from binary floating-point errors. The backend remains authoritative for every total.

const DECIMAL_PATTERN = /^\d+(\.\d+)?$/;

/** Number of decimal places written in a plain decimal string ("1.50" -> 2). */
export function decimalPlaces(text: string): number {
  const dot = text.indexOf('.');
  return dot < 0 ? 0 : text.length - dot - 1;
}

/** True when text is a non-negative plain decimal (no sign, exponent or thousands separators). */
export function isPlainDecimal(text: string): boolean {
  return DECIMAL_PATTERN.test(text.trim());
}

/** Converts a plain decimal string to an integer scaled by 10^scale. Extra digits are rejected. */
export function toScaled(text: string, scale: number): bigint {
  const value = text.trim();
  if (!isPlainDecimal(value) || decimalPlaces(value) > scale) {
    throw new RangeError(`"${text}" is not a decimal with at most ${scale} places.`);
  }
  const [whole, fraction = ''] = value.split('.');
  return BigInt(whole + fraction.padEnd(scale, '0'));
}

/** JSON numbers from the API (at most 2 decimals) as integer cents. */
export function numberToCents(value: number): bigint {
  return toScaled(Math.abs(value).toFixed(2), 2) * (value < 0 ? -1n : 1n);
}

export function centsToNumber(cents: bigint): number {
  return Number(cents) / 100;
}

/** Divides and rounds half away from zero (the backend's MidpointRounding.AwayFromZero). */
function divideRoundAwayFromZero(numerator: bigint, divisor: bigint): bigint {
  const negative = numerator < 0n;
  const magnitude = negative ? -numerator : numerator;
  const rounded = (magnitude * 2n + divisor) / (divisor * 2n);
  return negative ? -rounded : rounded;
}

/**
 * Preview of a sale line total: round(quantity x unit price, 2), midpoint away from zero, as computed by the
 * backend. Returns cents, or null when the quantity text is not valid.
 */
export function lineTotalCents(quantityText: string, unitPrice: number): bigint | null {
  try {
    const quantityMilli = toScaled(quantityText, 3);
    return divideRoundAwayFromZero(quantityMilli * numberToCents(unitPrice), 1000n);
  } catch {
    return null;
  }
}

export const MAX_QUANTITY = 1_000_000;

/** Units sold only in whole numbers (backend rule). */
export function requiresWholeQuantity(unit: MeasurementUnit): boolean {
  return unit === 'PIECE' || unit === 'PACKET';
}

/** Validation message for a sale quantity, or null when it is acceptable. Mirrors the documented API rules. */
export function quantityError(text: string, unit: MeasurementUnit): string | null {
  const value = text.trim();
  if (value === '') return 'Enter a quantity.';
  if (!isPlainDecimal(value)) return 'Enter a number such as 2 or 1.5.';
  if (decimalPlaces(value) > 3) return 'Use at most 3 decimal places.';
  if (requiresWholeQuantity(unit) && decimalPlaces(value) > 0 && !/^\d+\.0+$/.test(value)) {
    return `${unit === 'PIECE' ? 'Pieces' : 'Packets'} must be whole numbers.`;
  }
  const scaled = toScaled(value, 3);
  if (scaled <= 0n) return 'Quantity must be greater than 0.';
  if (scaled > BigInt(MAX_QUANTITY) * 1000n) return 'Quantity can be at most 1,000,000.';
  return null;
}

/** Validation message for a money amount (> 0, at most 2 decimals), or null. */
export function amountError(text: string, options: { allowZero?: boolean } = {}): string | null {
  const value = text.trim();
  if (value === '') return 'Enter an amount.';
  if (!isPlainDecimal(value)) return 'Enter an amount such as 250 or 99.50.';
  if (decimalPlaces(value) > 2) return 'Use at most 2 decimal places.';
  const cents = toScaled(value, 2);
  if (!options.allowZero && cents <= 0n) return 'Amount must be greater than 0.';
  if (cents > 999_999_999_999n) return 'Amount can be at most 9,999,999,999.99.';
  return null;
}
