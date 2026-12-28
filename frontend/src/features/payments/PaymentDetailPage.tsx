import { Undo2 } from 'lucide-react';
import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { CardsSkeleton, ErrorState, InlineAlert } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { useLedger } from '@/features/customers/hooks';
import { PaymentReceipt } from '@/features/payments/PaymentReceipt';
import { ReversePaymentDialog } from '@/features/payments/ReversePaymentDialog';
import NotFoundPage from '@/pages/errors/NotFoundPage';
import { ApiError } from '@/utils/errors';
import { formatDateTime } from '@/utils/format';
import { paymentRef } from '@/utils/reference';

/**
 * One recorded payment with its FIFO allocations, read from the customer's ledger (Shopkeeper only). A payment recorded
 * by mistake can be reversed here; a reversed payment stays visible, clearly marked.
 */
export default function PaymentDetailPage() {
  const params = useParams();
  const customerId = Number(params.customerId);
  const paymentId = Number(params.paymentId);
  const ledger = useLedger(customerId);
  const [reversing, setReversing] = useState(false);

  if (!Number.isInteger(customerId) || !Number.isInteger(paymentId)) return <NotFoundPage />;
  if (ledger.isPending) return <CardsSkeleton count={2} />;
  if (ledger.isError) {
    if (ledger.error instanceof ApiError && ledger.error.status === 404) return <NotFoundPage />;
    return <ErrorState error={ledger.error} onRetry={() => ledger.refetch()} />;
  }
  const payment = ledger.data.payments.find((item) => item.paymentId === paymentId);
  if (!payment) return <NotFoundPage />;

  return (
    <>
      <PageHeader
        title={paymentRef(payment.paymentId)}
        description={`Recorded ${formatDateTime(payment.recordedAt)}`}
        breadcrumbs={[{ label: 'Dashboard', to: '/shop' }, { label: 'Payments', to: '/shop/payments' }, { label: paymentRef(payment.paymentId) }]}
        actions={
          <>
            {!payment.isReversed && (
              <Button variant="outline" className="text-destructive hover:text-destructive" onClick={() => setReversing(true)}>
                <Undo2 /> Reverse payment
              </Button>
            )}
            <LinkButton to={`/shop/customers/${customerId}`} variant="outline">
              View customer
            </LinkButton>
          </>
        }
      />
      {payment.isReversed && (
        <InlineAlert variant="danger" className="mx-auto mb-6 max-w-xl" title={`Reversed ${formatDateTime(payment.reversedAt)}`}>
          {payment.reversalReason && <span className="block">Reason: {payment.reversalReason}</span>}
          <span className="block">This payment no longer counts. Its amount was returned to the sales below.</span>
        </InlineAlert>
      )}
      <Card className="mx-auto max-w-xl">
        <CardContent className="pt-6">
          <PaymentReceipt
            paymentId={payment.paymentId}
            customerName={ledger.data.name}
            amount={payment.amount}
            method={payment.method}
            paymentDate={payment.paymentDate}
            allocations={payment.allocations}
            saleLink={(saleId) => `/shop/sales/${saleId}`}
            reversed={payment.isReversed}
          />
        </CardContent>
      </Card>
      {!payment.isReversed && (
        <ReversePaymentDialog
          payment={payment}
          customerName={ledger.data.name}
          outstanding={ledger.data.outstanding}
          open={reversing}
          onOpenChange={setReversing}
        />
      )}
    </>
  );
}
