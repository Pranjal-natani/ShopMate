import { useState } from 'react';
import { toast } from 'sonner';
import { InlineAlert } from '@/components/feedback/States';
import { FormField } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Textarea } from '@/components/ui/input';
import { useReversePayment } from '@/features/payments/hooks';
import type { PaymentResponse } from '@/types/api';
import { MAX_REASON_LENGTH, reasonError } from '@/utils/corrections';
import { ApiError, errorMessage } from '@/utils/errors';
import { formatDate, formatMoney } from '@/utils/format';
import { paymentRef, saleRef } from '@/utils/reference';

/**
 * Confirms the reversal of a mistakenly recorded payment (Shopkeeper only). The payment stays in the history marked as
 * reversed; the amounts it paid are returned to the listed sales and the customer is notified.
 */
export function ReversePaymentDialog({
  payment,
  customerName,
  outstanding,
  open,
  onOpenChange,
}: {
  payment: PaymentResponse;
  customerName: string;
  outstanding: number;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const [reason, setReason] = useState('');
  const [touched, setTouched] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const reverse = useReversePayment();
  const problem = reasonError(reason);

  const close = (next: boolean) => {
    if (reverse.isPending) return;
    if (!next) {
      setReason('');
      setTouched(false);
      setFailure(null);
    }
    onOpenChange(next);
  };

  const submit = async () => {
    setTouched(true);
    if (problem) return;
    setFailure(null);
    try {
      const result = await reverse.mutateAsync({ paymentId: payment.paymentId, reason: reason.trim() });
      toast.success(`${paymentRef(payment.paymentId)} reversed`, {
        description: `${formatMoney(result.amount)} returned to the customer's balance. Outstanding now ${formatMoney(result.outstandingAfterReversal)}.`,
      });
      close(false);
    } catch (error) {
      // 409: already reversed (for example in another tab) or a simultaneous change; the page reloads the payment.
      setFailure(error instanceof ApiError && error.status === 409 ? `${errorMessage(error)} The page shows the current state.` : errorMessage(error));
    }
  };

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Reverse {paymentRef(payment.paymentId)}?</DialogTitle>
          <DialogDescription>
            Use this only for a payment recorded by mistake. The payment stays in the history marked as reversed and can never be counted again. Record the
            correct payment separately afterwards.
          </DialogDescription>
        </DialogHeader>
        {failure && (
          <InlineAlert variant="danger" title="The payment was not reversed">
            {failure}
          </InlineAlert>
        )}
        <dl className="space-y-2 rounded-lg bg-muted/50 p-4 text-sm">
          <div className="flex justify-between gap-4">
            <dt className="text-muted-foreground">Customer</dt>
            <dd className="font-medium">{customerName}</dd>
          </div>
          <div className="flex justify-between gap-4">
            <dt className="text-muted-foreground">Payment</dt>
            <dd className="tabular font-medium">
              {formatMoney(payment.amount)} · {payment.method === 'CASH' ? 'Cash' : 'UPI'} · {formatDate(payment.paymentDate)}
            </dd>
          </div>
          <div className="flex justify-between gap-4">
            <dt className="text-muted-foreground">Returned to</dt>
            <dd className="text-right">
              {payment.allocations.map((allocation) => (
                <span key={allocation.saleId} className="tabular block">
                  {saleRef(allocation.saleId)}: {formatMoney(allocation.amount)}
                </span>
              ))}
            </dd>
          </div>
          <div className="flex justify-between gap-4 border-t pt-2">
            <dt className="text-muted-foreground">Outstanding after reversal</dt>
            <dd className="tabular font-semibold">{formatMoney(outstanding + payment.amount)}</dd>
          </div>
        </dl>
        <FormField
          id="reversal-reason"
          label="Reason for the reversal"
          required
          error={touched ? (problem ?? undefined) : undefined}
          hint="Kept in the audit history and shown to the customer with the payment."
        >
          <Textarea
            id="reversal-reason"
            value={reason}
            maxLength={MAX_REASON_LENGTH}
            onChange={(event) => setReason(event.target.value)}
            onBlur={() => setTouched(true)}
            aria-invalid={touched && problem !== null}
            placeholder="For example: Recorded ₹5,000 instead of ₹500"
          />
        </FormField>
        <DialogFooter>
          <Button variant="outline" onClick={() => close(false)} disabled={reverse.isPending}>
            Cancel
          </Button>
          <Button variant="destructive" onClick={() => void submit()} loading={reverse.isPending} disabled={problem !== null}>
            Reverse payment
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
