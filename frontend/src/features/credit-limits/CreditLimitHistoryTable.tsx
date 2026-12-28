import { ArrowDownRight, ArrowUpRight } from 'lucide-react';
import { useState } from 'react';
import { Pagination } from '@/components/common/Pagination';
import { DataTable } from '@/components/tables/DataTable';
import { useCreditLimitHistory } from '@/features/customers/hooks';
import { formatDateTime, formatMoney } from '@/utils/format';

const PAGE_SIZE = 20;

/** Every credit-limit assignment and change for one customer, newest first (Shopkeeper only). */
export function CreditLimitHistoryTable({ customerId }: { customerId: number }) {
  const [page, setPage] = useState(1);
  const query = useCreditLimitHistory(customerId, page, PAGE_SIZE);

  return (
    <>
      <DataTable
        rows={query.data?.items}
        rowKey={(item) => item.id}
        isLoading={query.isPending}
        error={query.error}
        onRetry={() => query.refetch()}
        emptyTitle="No credit-limit history"
        emptyDescription="Customers registered before this feature have no first entry."
        columns={[
          { key: 'when', header: 'Changed at', cell: (item) => formatDateTime(item.changedAt) },
          {
            key: 'previous',
            header: 'Previous limit',
            align: 'right',
            cell: (item) => (item.previousCreditLimit === null ? <span className="text-muted-foreground">First assignment</span> : formatMoney(item.previousCreditLimit)),
          },
          {
            key: 'new',
            header: 'New limit',
            align: 'right',
            cell: (item) => {
              const up = item.previousCreditLimit === null || item.newCreditLimit > item.previousCreditLimit;
              return (
                <span className="inline-flex items-center gap-1 font-medium">
                  {item.previousCreditLimit !== null &&
                    (up ? <ArrowUpRight className="size-3.5 text-emerald-600" aria-label="Increased" /> : <ArrowDownRight className="size-3.5 text-destructive" aria-label="Decreased" />)}
                  {formatMoney(item.newCreditLimit)}
                </span>
              );
            },
          },
          { key: 'by', header: 'Changed by', cell: (item) => item.changedByName },
        ]}
      />
      {query.data && (
        <Pagination
          page={query.data.page}
          pageSize={query.data.pageSize}
          totalCount={query.data.totalCount}
          totalPages={query.data.totalPages}
          onPageChange={setPage}
          disabled={query.isFetching}
        />
      )}
    </>
  );
}
