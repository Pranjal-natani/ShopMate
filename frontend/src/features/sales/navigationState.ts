import type { RecordedSaleResponse, SaleCorrectionResultResponse } from '@/types/api';

/**
 * React Router state passed to the sale page right after a sale was recorded or corrected, so it can confirm the result.
 * Set by the new-sale and correct-sale pages; read with {@link readSaleNavigationState}.
 */
export type SaleNavigationState =
  | { recorded: RecordedSaleResponse; replayed: boolean }
  | { corrected: SaleCorrectionResultResponse };

/** What the sale page confirms for the sale it shows. */
export interface SaleConfirmation {
  /** The sale was just recorded (or found already recorded: `replayed`). */
  recorded: RecordedSaleResponse | null;
  replayed: boolean;
  /** The sale was just corrected. */
  corrected: SaleCorrectionResultResponse | null;
}

const NOTHING_TO_CONFIRM: SaleConfirmation = { recorded: null, replayed: false, corrected: null };

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function hasNumbers(value: Record<string, unknown>, keys: string[]): boolean {
  return keys.every((key) => typeof value[key] === 'number');
}

function isRecordedSale(value: unknown, saleId: number): value is RecordedSaleResponse {
  return (
    isRecord(value) &&
    value.saleId === saleId &&
    typeof value.dueDate === 'string' &&
    hasNumbers(value, ['totalAmount', 'customerOutstanding', 'customerAvailableCredit'])
  );
}

function isCorrectionResult(value: unknown, saleId: number): value is SaleCorrectionResultResponse {
  return (
    isRecord(value) &&
    isRecord(value.sale) &&
    value.sale.saleId === saleId &&
    hasNumbers(value, ['previousTotal', 'newTotal', 'customerOutstanding', 'customerAvailableCredit'])
  );
}

/**
 * Reads `location.state` for the sale page. History state survives reloads and can come from another page or an
 * older version, so anything that is missing, malformed or about another sale is ignored (nothing is confirmed).
 */
export function readSaleNavigationState(state: unknown, saleId: number): SaleConfirmation {
  if (!isRecord(state)) return NOTHING_TO_CONFIRM;
  const recorded = isRecordedSale(state.recorded, saleId) ? state.recorded : null;
  return {
    recorded,
    replayed: recorded !== null && state.replayed === true,
    corrected: isCorrectionResult(state.corrected, saleId) ? state.corrected : null,
  };
}
