import { Banknote, Smartphone } from 'lucide-react';
import { useWatch, type UseFormReturn } from 'react-hook-form';
import { InlineAlert } from '@/components/feedback/States';
import { FormField, MoneyInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { cn } from '@/lib/utils';
import type { PaymentForm } from '@/schemas/forms';
import type { CustomerResponse, PaymentMethod } from '@/types/api';
import { formatMoney } from '@/utils/format';
import { paymentAmountError } from '@/utils/payments';

const METHODS: { value: PaymentMethod; label: string; icon: typeof Banknote }[] = [
  { value: 'CASH', label: 'Cash', icon: Banknote },
  { value: 'UPI', label: 'UPI', icon: Smartphone },
];

/**
 * The payment details for the selected customer: amount (checked live against the outstanding balance on screen),
 * method and date. `onReview` receives valid form values; the page re-checks them against the latest balance.
 */
export function PaymentFormArea({
  customer,
  form,
  today,
  failure,
  onReview,
}: {
  customer: CustomerResponse | null;
  form: UseFormReturn<PaymentForm>;
  today: string;
  failure: string | null;
  onReview: (values: PaymentForm) => Promise<void>;
}) {
  const errors = form.formState.errors;
  const method = useWatch({ control: form.control, name: 'method' });
  const amount = useWatch({ control: form.control, name: 'amount' });

  if (!customer) {
    return <p className="rounded-lg border border-dashed px-4 py-10 text-center text-sm text-muted-foreground">Choose a customer first.</p>;
  }

  if (customer.outstanding <= 0) {
    return (
      <InlineAlert variant="success" title="Nothing outstanding">
        {customer.name} has no outstanding balance, so there is nothing to pay.
      </InlineAlert>
    );
  }

  // Immediate feedback against the outstanding balance on screen; checked again against the latest balance on review,
  // and by the server inside its transaction.
  const liveAmountError = amount.trim() !== '' ? paymentAmountError(amount, customer.outstanding) : null;
  const canReview = amount.trim() !== '' && liveAmountError === null;

  return (
    <form onSubmit={form.handleSubmit(onReview)} className="space-y-5" noValidate>
      {failure && (
        <InlineAlert variant="danger" title="The payment was not recorded">
          {failure}
        </InlineAlert>
      )}
      <FormField
        id="pay-amount"
        label="Amount received"
        required
        error={liveAmountError ?? errors.amount?.message}
        hint={`Latest outstanding balance: ${formatMoney(customer.outstanding)}. The amount cannot be more than this.`}
      >
        <div className="flex gap-2">
          <MoneyInput id="pay-amount" placeholder="0.00" {...form.register('amount')} aria-invalid={!!(liveAmountError ?? errors.amount)} className="text-lg" />
          <Button type="button" variant="outline" onClick={() => form.setValue('amount', customer.outstanding.toFixed(2), { shouldValidate: true })}>
            Full balance
          </Button>
        </div>
      </FormField>
      <fieldset className="space-y-1.5">
        <legend className="text-sm font-medium">Method</legend>
        <div className="grid grid-cols-2 gap-3">
          {METHODS.map((option) => (
            <label
              key={option.value}
              className={cn(
                'flex cursor-pointer items-center gap-3 rounded-lg border p-3 transition-colors has-[:focus-visible]:ring-2 has-[:focus-visible]:ring-ring/40',
                method === option.value ? 'border-primary bg-primary/5' : 'hover:bg-muted/50',
              )}
            >
              <input type="radio" value={option.value} {...form.register('method')} className="sr-only" />
              <option.icon className={cn('size-5', method === option.value ? 'text-primary' : 'text-muted-foreground')} />
              <span className="font-medium">{option.label}</span>
            </label>
          ))}
        </div>
        {errors.method && <p className="text-xs font-medium text-destructive">{errors.method.message}</p>}
      </fieldset>
      <FormField id="pay-date" label="Payment date" required error={errors.paymentDate?.message} hint="The date the money was received. It cannot be in the future.">
        <Input id="pay-date" type="date" max={today} {...form.register('paymentDate')} aria-invalid={!!errors.paymentDate} className="sm:w-52" />
      </FormField>
      <div className="flex justify-end">
        <Button type="submit" size="lg" disabled={!canReview} loading={form.formState.isSubmitting}>
          Review payment
        </Button>
      </div>
    </form>
  );
}
