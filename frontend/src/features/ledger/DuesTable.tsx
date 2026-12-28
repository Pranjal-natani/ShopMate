import { Link } from 'react-router-dom';
import { DueStatusBadge } from '@/components/common/StatusBadges';
import { DataTable } from '@/components/tables/DataTable';
import { cn } from '@/lib/utils';
import type { DueItemResponse } from '@/types/api';
import { formatDate, formatMoney } from '@/utils/format';
import { saleRef } from '@/utils/reference';

function dueText(item: DueItemResponse): string {
  if (item.dueStatus === 'PAID') return 'Paid';
  if (item.daysUntilDue === 0) return 'Due today';
  if (item.daysUntilDue > 0) return `In ${item.daysUntilDue} day${item.daysUntilDue === 1 ? '' : 's'}`;
  const days = -item.daysUntilDue;
  return `${days} day${days === 1 ? '' : 's'} overdue`;
}

/** Sale-wise due dates as reported by the server (PAID, UPCOMING, DUE_SOON, OVERDUE). */
export function DuesTable({ items, saleLink, hidePaid = false }: { items: DueItemResponse[]; saleLink?: (saleId: number) => string; hidePaid?: boolean }) {
  const rows = hidePaid ? items.filter((item) => item.dueStatus !== 'PAID') : items;
  return (
    <DataTable
      rows={rows}
      rowKey={(item) => item.saleId}
      emptyTitle={hidePaid ? 'Nothing is due' : 'No purchases yet'}
      emptyDescription={hidePaid ? 'Everything has been paid.' : undefined}
      columns={[
        {
          key: 'sale',
          header: 'Sale',
          cell: (item) =>
            saleLink ? (
              <Link to={saleLink(item.saleId)} className="font-medium text-primary hover:underline">
                {saleRef(item.saleId)}
              </Link>
            ) : (
              <span className="font-medium">{saleRef(item.saleId)}</span>
            ),
        },
        { key: 'saleDate', header: 'Sale date', hideOnMobile: true, cell: (item) => formatDate(item.saleDate) },
        {
          key: 'dueDate',
          header: 'Due date',
          cell: (item) => (
            <div>
              <p className={cn('font-medium', item.dueStatus === 'OVERDUE' && 'text-destructive', item.dueStatus === 'DUE_SOON' && 'text-amber-700')}>{formatDate(item.dueDate)}</p>
              <p className="text-xs text-muted-foreground">{dueText(item)}</p>
            </div>
          ),
        },
        { key: 'total', header: 'Total', align: 'right', hideOnMobile: true, cell: (item) => formatMoney(item.totalAmount) },
        { key: 'paid', header: 'Paid', align: 'right', hideOnMobile: true, cell: (item) => formatMoney(item.paidAmount) },
        { key: 'outstanding', header: 'Outstanding', align: 'right', cell: (item) => <span className="font-medium">{formatMoney(item.outstandingAmount)}</span> },
        { key: 'status', header: 'Payment', cell: (item) => <DueStatusBadge status={item.dueStatus} /> },
      ]}
    />
  );
}
