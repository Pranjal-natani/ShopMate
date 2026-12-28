import { ChevronLeft, ChevronRight } from 'lucide-react';
import { useEffect } from 'react';
import { Button } from '@/components/ui/button';
import { formatCount } from '@/utils/format';
import { clampPage } from '@/utils/paging';

export function Pagination({
  page,
  pageSize,
  totalCount,
  totalPages,
  onPageChange,
  disabled = false,
}: {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  onPageChange: (page: number) => void;
  disabled?: boolean;
}) {
  const clamped = clampPage(page, totalPages);
  // Move to the last existing page instead of showing an empty page with an impossible range.
  useEffect(() => {
    if (clamped !== page && totalCount > 0) onPageChange(clamped);
  }, [clamped, page, totalCount, onPageChange]);

  if (totalCount === 0 || clamped !== page) return null;
  const first = (page - 1) * pageSize + 1;
  const last = Math.min(page * pageSize, totalCount);
  return (
    <nav aria-label="Pagination" className="flex flex-col items-center justify-between gap-2 border-t px-4 py-3 text-sm sm:flex-row">
      <p className="text-muted-foreground" aria-live="polite">
        Showing <span className="font-medium text-foreground">{formatCount(first)}</span>–
        <span className="font-medium text-foreground">{formatCount(last)}</span> of{' '}
        <span className="font-medium text-foreground">{formatCount(totalCount)}</span>
      </p>
      <div className="flex items-center gap-2">
        <Button variant="outline" size="sm" disabled={disabled || page <= 1} onClick={() => onPageChange(page - 1)} aria-label="Previous page">
          <ChevronLeft /> <span className="hidden sm:inline">Previous</span>
        </Button>
        <span className="tabular px-1 text-muted-foreground" aria-current="page">
          Page {page} of {Math.max(totalPages, 1)}
        </span>
        <Button variant="outline" size="sm" disabled={disabled || page >= totalPages} onClick={() => onPageChange(page + 1)} aria-label="Next page">
          <span className="hidden sm:inline">Next</span> <ChevronRight />
        </Button>
      </div>
    </nav>
  );
}
