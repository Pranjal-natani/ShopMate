import type { MouseEvent, ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { EmptyState, ErrorState, TableSkeleton } from '@/components/feedback/States';
import { Table, TableBody, TableCell, TableFooter, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { cn } from '@/lib/utils';

export interface Column<T> {
  key: string;
  header: ReactNode;
  cell: (row: T) => ReactNode;
  align?: 'left' | 'right' | 'center';
  className?: string;
  /** Hidden below the md breakpoint to keep small screens readable. */
  hideOnMobile?: boolean;
}

const alignClass = { left: 'text-left', right: 'text-right', center: 'text-center' } as const;

/** Clicks on links, buttons and form controls inside a row keep their own behaviour. */
function fromInteractiveChild(event: MouseEvent<HTMLElement>): boolean {
  const target = event.target as HTMLElement;
  return !!target.closest('a, button, input, select, textarea, [role="menuitem"]') && target !== event.currentTarget;
}

const srAction =
  'sr-only focus-visible:not-sr-only focus-visible:absolute focus-visible:inset-y-1 focus-visible:left-1 focus-visible:z-10 focus-visible:flex focus-visible:items-center focus-visible:rounded-md focus-visible:bg-card focus-visible:px-2 focus-visible:text-sm focus-visible:font-medium focus-visible:text-primary focus-visible:ring-2 focus-visible:ring-ring';

/**
 * Table with built-in loading, error and empty states; scrolls horizontally on small screens.
 * Rows can open a page (`rowHref`) or run an action (`onRowClick`). The whole row is a mouse target; keyboard and
 * screen-reader users get one real link or button per row (visible when focused), so no interactive elements
 * are nested inside each other.
 */
export function DataTable<T>({
  columns,
  rows,
  rowKey,
  isLoading = false,
  error,
  onRetry,
  emptyTitle = 'Nothing to show yet',
  emptyDescription,
  emptyAction,
  rowHref,
  onRowClick,
  footer,
  rowLabel,
}: {
  columns: Column<T>[];
  rows: T[] | undefined;
  rowKey: (row: T) => string | number;
  isLoading?: boolean;
  error?: unknown;
  onRetry?: () => void;
  emptyTitle?: string;
  emptyDescription?: string;
  emptyAction?: ReactNode;
  rowHref?: (row: T) => string;
  onRowClick?: (row: T) => void;
  footer?: ReactNode;
  rowLabel?: (row: T) => string;
}) {
  const navigate = useNavigate();
  if (isLoading) return <TableSkeleton columns={Math.min(columns.length, 6)} />;
  if (error) return <ErrorState error={error} onRetry={onRetry} />;
  if (!rows || rows.length === 0) return <EmptyState title={emptyTitle} description={emptyDescription} action={emptyAction} />;

  const activate = (row: T) => {
    if (rowHref) navigate(rowHref(row));
    else onRowClick?.(row);
  };
  const interactive = !!rowHref || !!onRowClick;

  return (
    <Table>
      <TableHeader>
        <TableRow className="hover:bg-transparent">
          {columns.map((column) => (
            <TableHead key={column.key} className={cn(alignClass[column.align ?? 'left'], column.hideOnMobile && 'hidden md:table-cell', column.className)}>
              {column.header}
            </TableHead>
          ))}
        </TableRow>
      </TableHeader>
      <TableBody>
        {rows.map((row) => {
          const label = rowLabel?.(row) ?? 'Open';
          return (
            <TableRow
              key={rowKey(row)}
              className={cn(interactive && 'cursor-pointer focus-within:bg-muted/40')}
              onClick={interactive ? (event) => !fromInteractiveChild(event) && activate(row) : undefined}
            >
              {columns.map((column, index) => (
                <TableCell
                  key={column.key}
                  className={cn(
                    alignClass[column.align ?? 'left'],
                    column.align === 'right' && 'tabular',
                    column.hideOnMobile && 'hidden md:table-cell',
                    index === 0 && interactive && 'relative',
                    column.className,
                  )}
                >
                  {index === 0 &&
                    interactive &&
                    (rowHref ? (
                      <Link to={rowHref(row)} className={srAction}>
                        {label}
                      </Link>
                    ) : (
                      <button type="button" className={srAction} onClick={() => activate(row)}>
                        {label}
                      </button>
                    ))}
                  {column.cell(row)}
                </TableCell>
              ))}
            </TableRow>
          );
        })}
      </TableBody>
      {footer && <TableFooter>{footer}</TableFooter>}
    </Table>
  );
}
