import { ArrowRight } from 'lucide-react';
import { SaleItemsTable } from '@/features/ledger/SaleItemsTable';
import type { SaleCorrectionResponse } from '@/types/api';
import { formatDateTime, formatMoney } from '@/utils/format';

/** A sale's corrections, oldest first, each with the complete item snapshots before and after. */
export function SaleCorrectionHistory({ corrections }: { corrections: SaleCorrectionResponse[] }) {
  if (corrections.length === 0) return <p className="text-sm text-muted-foreground">No corrections.</p>;
  return (
    <ol className="space-y-6">
      {corrections.map((correction, index) => (
        <li key={correction.correctionId} className="rounded-lg border">
          <div className="flex flex-col gap-1 border-b bg-muted/40 px-4 py-3 text-sm sm:flex-row sm:items-start sm:justify-between">
            <div>
              <p className="font-medium">
                Correction {index + 1} · {formatDateTime(correction.correctedAt)} · {correction.correctedByName || `User ${correction.correctedByUserId}`}
              </p>
              <p className="mt-0.5 text-muted-foreground">Reason: {correction.reason}</p>
            </div>
            <p className="tabular inline-flex shrink-0 items-center gap-1.5 font-medium">
              <span className="text-muted-foreground line-through">{formatMoney(correction.previousTotal)}</span>
              <ArrowRight className="size-4 text-muted-foreground" aria-label="changed to" />
              <span>{formatMoney(correction.newTotal)}</span>
            </p>
          </div>
          <div className="grid gap-0 lg:grid-cols-2 lg:divide-x">
            <div>
              <p className="px-4 pt-3 text-xs font-medium tracking-wide text-muted-foreground uppercase">Before</p>
              <SaleItemsTable items={correction.previousItems} total={correction.previousTotal} />
            </div>
            <div className="border-t lg:border-t-0">
              <p className="px-4 pt-3 text-xs font-medium tracking-wide text-muted-foreground uppercase">After</p>
              <SaleItemsTable items={correction.newItems} total={correction.newTotal} />
            </div>
          </div>
          {correction.paidAmount > 0 && (
            <p className="border-t px-4 py-2 text-xs text-muted-foreground">Already paid at the time: {formatMoney(correction.paidAmount)} (unchanged).</p>
          )}
        </li>
      ))}
    </ol>
  );
}
