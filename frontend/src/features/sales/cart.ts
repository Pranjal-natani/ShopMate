import type { MeasurementUnit, ProductResponse } from '@/types/api';
import { lineTotalCents, quantityError, requiresWholeQuantity } from '@/utils/decimal';

export interface CartLine {
  product: ProductResponse;
  quantity: string;
  /** Set when the product was deactivated after it was added to the sale. */
  unavailable?: boolean;
}

export interface CartLineView extends CartLine {
  error: string | null;
  /** Preview only; null while the quantity is not valid. */
  lineTotalCents: bigint | null;
}

export const MAX_SALE_LINES = 100;

/** Validates each line and previews totals with the backend's rounding (round half away from zero, 2 decimals). */
export function evaluateCart(lines: CartLine[]): { lines: CartLineView[]; totalCents: bigint; valid: boolean } {
  const views = lines.map((line) => {
    if (line.unavailable) return { ...line, error: 'No longer available for sale. Remove it from the sale.', lineTotalCents: null };
    const error = quantityError(line.quantity, line.product.unit);
    const total = error ? null : lineTotalCents(line.quantity, line.product.sellingPrice);
    const zeroLine = total !== null && total === 0n;
    return { ...line, error: zeroLine ? 'This quantity is worth less than ₹0.01.' : error, lineTotalCents: zeroLine ? null : total };
  });
  const valid = views.length > 0 && views.length <= MAX_SALE_LINES && views.every((line) => line.error === null);
  const totalCents = views.reduce((sum, line) => sum + (line.lineTotalCents ?? 0n), 0n);
  return { lines: views, totalCents, valid };
}

/** How much one minus/plus click changes a quantity: 1 piece or packet, 50 g, or 0.5 kg or litre. */
function quantityStep(unit: MeasurementUnit): number {
  if (requiresWholeQuantity(unit)) return 1;
  return unit === 'GRAM' ? 50 : 0.5;
}

/**
 * The quantity after one minus/plus click: never less than one step and rounded to 3 decimals (the stored
 * precision). Text that is not a number counts as 0.
 */
export function stepQuantity(unit: MeasurementUnit, quantity: string, direction: 1 | -1): string {
  const step = quantityStep(unit);
  const current = Number(quantity) || 0;
  const next = Math.max(step, Math.round((current + direction * step) * 1000) / 1000);
  return String(next);
}

/** Request items: quantities are sent as JSON numbers parsed from the exact decimal text. */
export function toSaleItems(lines: CartLine[]): { productId: number; quantity: number }[] {
  return lines.map((line) => ({ productId: line.product.productId, quantity: Number(line.quantity.trim()) }));
}

export interface PriceCheck {
  lines: CartLine[];
  changed: string[];
  unavailable: string[];
}

/**
 * Compares the cart with the current active products (fetched just before recording). Lines take the current
 * price and unit; products no longer listed are marked unavailable. The backend always uses its own prices, so
 * this only keeps the preview and the credit check honest.
 */
export function applyCurrentPrices(lines: CartLine[], current: ProductResponse[]): PriceCheck {
  const byId = new Map(current.map((product) => [product.productId, product]));
  const changed: string[] = [];
  const unavailable: string[] = [];
  const next = lines.map((line) => {
    const latest = byId.get(line.product.productId);
    if (!latest) {
      if (!line.unavailable) unavailable.push(line.product.name);
      return { ...line, unavailable: true };
    }
    if (latest.sellingPrice !== line.product.sellingPrice || latest.unit !== line.product.unit || latest.name !== line.product.name) {
      changed.push(latest.name);
    }
    return { ...line, product: latest, unavailable: false };
  });
  return { lines: next, changed, unavailable };
}
