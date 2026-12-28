import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { SummaryRow } from '@/features/sales/CorrectionSummaryCard';
import type { SaleDetailResponse } from '@/types/api';
import type { CorrectionSummary } from '@/utils/corrections';
import { formatMoney } from '@/utils/format';
import { saleRef } from '@/utils/reference';

export function ConfirmCorrectionDialog({
  open,
  sale,
  customerName,
  summary,
  reason,
  correcting,
  onCancel,
  onConfirm,
}: {
  open: boolean;
  sale: SaleDetailResponse;
  customerName: string;
  summary: CorrectionSummary;
  reason: string;
  correcting: boolean;
  onCancel: () => void;
  onConfirm: () => void;
}) {
  return (
    <Dialog open={open} onOpenChange={(isOpen) => !isOpen && !correcting && onCancel()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Correct {saleRef(sale.saleId)}?</DialogTitle>
          <DialogDescription>
            The original items stay in the sale's history with your reason. {customerName} is notified that the purchase was corrected.
          </DialogDescription>
        </DialogHeader>
        <dl className="space-y-2 rounded-lg bg-muted/50 p-4 text-sm">
          <SummaryRow label="Total" value={`${formatMoney(sale.totalAmount)} → ${summary.newTotal === null ? '—' : formatMoney(summary.newTotal)}`} strong />
          <SummaryRow label="Customer outstanding after" value={summary.customerOutstandingAfter === null ? '—' : formatMoney(summary.customerOutstandingAfter)} />
          <div className="flex flex-col gap-1 border-t pt-2">
            <dt className="text-muted-foreground">Reason</dt>
            <dd className="whitespace-pre-wrap">{reason.trim()}</dd>
          </div>
        </dl>
        <DialogFooter>
          <Button variant="outline" onClick={onCancel} disabled={correcting}>
            Back
          </Button>
          <Button onClick={onConfirm} loading={correcting}>
            Correct sale
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
