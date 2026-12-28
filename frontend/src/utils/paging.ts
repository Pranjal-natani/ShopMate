/** The page to show when the requested one is out of range (for example an old link after records were removed). */
export function clampPage(page: number, totalPages: number): number {
  if (!Number.isFinite(page) || page < 1) return 1;
  return totalPages > 0 && page > totalPages ? totalPages : Math.floor(page);
}
