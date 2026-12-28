import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useSearchParams } from 'react-router-dom';
import { toast } from 'sonner';
import { PageHeader } from '@/components/common/PageHeader';
import { UncertainOutcomeAlert } from '@/components/feedback/UncertainOutcomeAlert';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { CreditSummary } from '@/features/customers/components/CreditSummary';
import { CustomerSelector } from '@/features/customers/components/CustomerSelector';
import { useCustomer } from '@/features/customers/hooks';
import { PaymentConfirmDialog } from '@/features/payments/PaymentConfirmDialog';
import { PaymentFormArea } from '@/features/payments/PaymentFormArea';
import { RecordedPaymentView, type RecordedPayment } from '@/features/payments/RecordedPaymentView';
import { useRecordPayment } from '@/features/payments/hooks';
import { useIdempotencyKeys } from '@/hooks/useIdempotencyKeys';
import { useShopToday } from '@/hooks/useShop';
import { paymentSchema, type PaymentForm } from '@/schemas/forms';
import type { PaymentMethod, RecordPaymentRequest } from '@/types/api';
import { formatMoney } from '@/utils/format';
import { applyServerError } from '@/utils/formErrors';
import { classifyFailedAttempt, type UncertainOutcome } from '@/utils/idempotency';
import { paymentAmountError } from '@/utils/payments';

/** Records a verified Cash or UPI payment (Shopkeeper only). The server applies it to the oldest unpaid sales. */
export default function RecordPaymentPage() {
  const [params] = useSearchParams();
  const { today } = useShopToday();
  const presetId = Number(params.get('customerId')) || null;
  const [customerId, setCustomerId] = useState<number | null>(presetId);
  const [pending, setPending] = useState<RecordPaymentRequest | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const [receipt, setReceipt] = useState<RecordedPayment | null>(null);
  const [uncertain, setUncertain] = useState<(UncertainOutcome & { request: RecordPaymentRequest }) | null>(null);
  const keys = useIdempotencyKeys();
  const customerQuery = useCustomer(customerId);
  const record = useRecordPayment();
  const customer = customerId !== null ? (customerQuery.data ?? null) : null;

  const form = useForm<PaymentForm>({ resolver: zodResolver(paymentSchema), defaultValues: { amount: '', method: 'CASH', paymentDate: today } });

  // "Today" is first computed with the default time zone; once the shop's zone is known, update the default
  // unless the user already chose a date.
  useEffect(() => {
    if (!form.getFieldState('paymentDate').isDirty && form.getValues('paymentDate') !== today) {
      form.setValue('paymentDate', today, { shouldDirty: false });
    }
  }, [today, form]);

  const review = async (values: PaymentForm) => {
    setFailure(null);
    if (!customer) return;
    // Re-read the customer so the check uses the latest outstanding balance (another payment, sale, correction or
    // reversal may have been recorded since the page was opened).
    const latest = (await customerQuery.refetch()).data ?? customer;
    const amountProblem = paymentAmountError(values.amount, latest.outstanding);
    if (amountProblem) {
      form.setError('amount', { message: amountProblem });
      return;
    }
    if (values.paymentDate > today) {
      form.setError('paymentDate', { message: 'The payment date cannot be in the future.' });
      return;
    }
    setPending({ customerId: latest.customerId, amount: Number(values.amount), method: values.method as PaymentMethod, paymentDate: values.paymentDate });
  };

  const send = async (request: RecordPaymentRequest) => {
    if (!customer) return;
    setFailure(null);
    try {
      const result = await record.mutateAsync({ request, idempotencyKey: keys.keyFor(request) });
      keys.complete();
      setUncertain(null);
      setReceipt({ payment: result.payment, customer, replayed: result.replayed });
      setPending(null);
      toast.success(result.replayed ? 'This payment was already recorded' : 'Payment recorded', { description: `${formatMoney(result.payment.amount)} from ${customer.name}` });
    } catch (error) {
      setPending(null);
      const attempt = classifyFailedAttempt(error, keys);
      if (attempt.kind === 'uncertain') {
        setUncertain({ reason: attempt.reason, alreadyRecorded: attempt.alreadyRecorded, request });
      } else {
        setFailure(applyServerError(error, form.setError, { amount: /amount|outstanding/i, paymentDate: /date/i, method: /method/i }));
      }
      void customerQuery.refetch();
    }
  };

  const confirm = () => {
    if (pending) void send(pending);
  };

  /** The user has checked the payment list and knows the uncertain attempt's outcome: start a new operation with a new key. */
  const resetUncertain = () => {
    keys.complete();
    setUncertain(null);
    void customerQuery.refetch();
  };

  const startOver = () => {
    keys.complete();
    setUncertain(null);
    setReceipt(null);
    setFailure(null);
    setCustomerId(null);
    form.reset({ amount: '', method: 'CASH', paymentDate: today });
  };

  const breadcrumbs = [{ label: 'Dashboard', to: '/shop' }, { label: 'Payments', to: '/shop/payments' }, { label: 'Record payment' }];

  if (receipt) {
    return <RecordedPaymentView recorded={receipt} breadcrumbs={breadcrumbs} onRecordAnother={startOver} />;
  }

  return (
    <>
      <PageHeader title="Record payment" description="Record a payment received from a customer. It is applied to their oldest unpaid sales first." breadcrumbs={breadcrumbs} />
      <div className="grid gap-6 lg:grid-cols-5">
        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle>Customer</CardTitle>
            <CardDescription>Search by name or phone number.</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            <CustomerSelector
              customerId={customerId}
              query={customerQuery}
              onSelect={(selected) => {
                setFailure(null);
                setCustomerId(selected.customerId);
              }}
              onClear={() => setCustomerId(null)}
              autoFocus={presetId === null}
            />
            {customer && <CreditSummary customer={customer} showEligibility={false} />}
          </CardContent>
        </Card>

        <Card className="lg:col-span-3">
          <CardHeader>
            <CardTitle>Payment details</CardTitle>
            <CardDescription>Record only payments you have received. A recorded payment is never edited; a mistake is reversed from the payment's page.</CardDescription>
          </CardHeader>
          <CardContent className="space-y-4">
            {uncertain && (
              <UncertainOutcomeAlert
                kind="payment"
                reason={uncertain.reason}
                alreadyRecorded={uncertain.alreadyRecorded}
                checkHref={`/shop/customers/${uncertain.request.customerId}`}
                retrying={record.isPending}
                onRetry={() => void send(uncertain.request)}
                onStartOver={resetUncertain}
              />
            )}
            <PaymentFormArea customer={customer} form={form} today={today} failure={failure} onReview={review} />
          </CardContent>
        </Card>
      </div>

      <PaymentConfirmDialog request={pending} customer={customer} recording={record.isPending} onCancel={() => setPending(null)} onConfirm={confirm} />
    </>
  );
}
