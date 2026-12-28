/** Newest first by business date, then by id (the order the ledger and statement screens use). */
export function sortSalesNewestFirst<T extends { saleDate: string; saleId: number }>(sales: T[]): T[] {
  return [...sales].sort((a, b) => (a.saleDate === b.saleDate ? b.saleId - a.saleId : a.saleDate < b.saleDate ? 1 : -1));
}

export function sortPaymentsNewestFirst<T extends { paymentDate: string; paymentId: number }>(payments: T[]): T[] {
  return [...payments].sort((a, b) => (a.paymentDate === b.paymentDate ? b.paymentId - a.paymentId : a.paymentDate < b.paymentDate ? 1 : -1));
}
