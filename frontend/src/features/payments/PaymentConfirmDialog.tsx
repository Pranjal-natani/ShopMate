import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import type { CustomerResponse, RecordPaymentRequest } from '@/types/api';
import { formatDate, formatMoney } from '@/utils/format';

/** Final check before a payment is recorded. Open while `request` is set; cannot be dismissed while recording. */
export function PaymentConfirmDialog({
  request,
  customer,
  recording,
  onCancel,
  onConfirm,
}: {
  request: RecordPaymentRequest | null;
  customer: CustomerResponse | null;
  recording: boolean;
  onCancel: () => void;
  onConfirm: () => void;
}) {
  return (
    <Dialog open={request !== null} onOpenChange={(open) => !open && !recording && onCancel()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Confirm payment</DialogTitle>
          <DialogDescription>Check the details. A recorded payment is never edited or deleted; a mistake can only be reversed.</DialogDescription>
        </DialogHeader>
        {request && customer && (
          <dl className="space-y-2 rounded-lg bg-muted/50 p-4 text-sm">
            <div className="flex justify-between">
              <dt className="text-muted-foreground">Customer</dt>
              <dd className="font-medium">{customer.name}</dd>
            </div>
            <div className="flex justify-between">
              <dt className="text-muted-foreground">Amount</dt>
              <dd className="tabular text-lg font-semibold text-emerald-700">{formatMoney(request.amount)}</dd>
            </div>
            <div className="flex justify-between">
              <dt className="text-muted-foreground">Method</dt>
              <dd className="font-medium">{request.method === 'CASH' ? 'Cash' : 'UPI'}</dd>
            </div>
            <div className="flex justify-between">
              <dt className="text-muted-foreground">Payment date</dt>
              <dd>{formatDate(request.paymentDate)}</dd>
            </div>
            <div className="flex justify-between border-t pt-2">
              <dt className="text-muted-foreground">Outstanding before</dt>
              <dd className="tabular">{formatMoney(customer.outstanding)}</dd>
            </div>
          </dl>
        )}
        <DialogFooter>
          <Button variant="outline" onClick={onCancel} disabled={recording}>
            Back
          </Button>
          <Button variant="success" onClick={onConfirm} loading={recording}>
            Record payment
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
