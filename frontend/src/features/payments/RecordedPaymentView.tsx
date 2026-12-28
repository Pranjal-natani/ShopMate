import { Link } from 'react-router-dom';
import { PageHeader } from '@/components/common/PageHeader';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardFooter } from '@/components/ui/card';
import { PaymentReceipt } from '@/features/payments/PaymentReceipt';
import type { CustomerResponse, RecordedPaymentResponse } from '@/types/api';

export interface RecordedPayment {
  payment: RecordedPaymentResponse;
  customer: CustomerResponse;
  /** True when the server returned an earlier payment with the same Idempotency-Key instead of recording a new one. */
  replayed: boolean;
}

export function RecordedPaymentView({
  recorded,
  breadcrumbs,
  onRecordAnother,
}: {
  recorded: RecordedPayment;
  breadcrumbs: { label: string; to?: string }[];
  onRecordAnother: () => void;
}) {
  const { payment, customer, replayed } = recorded;
  return (
    <>
      <PageHeader title="Payment recorded" breadcrumbs={breadcrumbs} />
      <Card className="mx-auto max-w-xl">
        <CardContent className="pt-6">
          <PaymentReceipt
            title={replayed ? 'This payment had already been recorded' : payment.message}
            paymentId={payment.paymentId}
            customerName={customer.name}
            amount={payment.amount}
            method={payment.method}
            paymentDate={payment.paymentDate}
            allocations={payment.allocations}
            outstandingAfter={payment.outstandingAfterPayment}
            saleLink={(saleId) => `/shop/sales/${saleId}`}
          />
        </CardContent>
        <CardFooter className="flex-wrap justify-end">
          <Button variant="outline" asChild>
            <Link to={`/shop/customers/${customer.customerId}`}>View customer</Link>
          </Button>
          <Button onClick={onRecordAnother}>Record another payment</Button>
        </CardFooter>
      </Card>
    </>
  );
}
