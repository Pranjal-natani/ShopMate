import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { toast } from 'sonner';
import { InlineAlert } from '@/components/feedback/States';
import { FormField, MoneyInput, PasswordInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { useCreateCustomer, useSetCreditLimit, useUpdateCustomer } from '@/features/customers/hooks';
import { PASSWORD_HINT, PHONE_MAX_LENGTH } from '@/schemas/common';
import {
  createCustomerSchema,
  creditLimitSchema,
  updateCustomerSchema,
  type CreateCustomerForm,
  type CreditLimitForm,
  type UpdateCustomerForm,
} from '@/schemas/forms';
import type { CustomerResponse } from '@/types/api';
import { formatMoney } from '@/utils/format';
import { applyServerError } from '@/utils/formErrors';

export function CreateCustomerDialog({ open, onOpenChange, onCreated }: { open: boolean; onOpenChange: (open: boolean) => void; onCreated: (customer: CustomerResponse) => void }) {
  const create = useCreateCustomer();
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<CreateCustomerForm>({
    resolver: zodResolver(createCustomerSchema),
    defaultValues: { name: '', phone: '', creditLimit: '', email: '', password: '' },
  });
  const errors = form.formState.errors;

  const close = (next: boolean) => {
    if (form.formState.isSubmitting) return;
    if (!next) {
      form.reset();
      setFailure(null);
    }
    onOpenChange(next);
  };

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    try {
      const customer = await create.mutateAsync({
        name: values.name,
        phone: values.phone,
        creditLimit: Number(values.creditLimit),
        email: values.email,
        password: values.password,
      });
      toast.success('Customer registered', { description: `${customer.name} must choose a new password at the first login.` });
      form.reset();
      onOpenChange(false);
      onCreated(customer);
    } catch (error) {
      setFailure(
        applyServerError(error, form.setError, {
          email: /email/i,
          password: /password/i,
          phone: /phone/i,
          creditLimit: /credit limit/i,
          name: /name/i,
        }),
      );
    }
  });

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent className="max-w-xl">
        <DialogHeader>
          <DialogTitle>Register customer</DialogTitle>
          <DialogDescription>Creates the customer and their login. The customer must choose a new password at the first login.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
          <div className="grid gap-4 sm:grid-cols-2">
            <FormField id="c-name" label="Full name" required error={errors.name?.message}>
              <Input id="c-name" {...form.register('name')} aria-invalid={!!errors.name} />
            </FormField>
            <FormField id="c-phone" label="Phone" required error={errors.phone?.message}>
              <Input id="c-phone" type="tel" inputMode="tel" maxLength={PHONE_MAX_LENGTH} {...form.register('phone')} aria-invalid={!!errors.phone} />
            </FormField>
          </div>
          <FormField id="c-limit" label="Credit limit" required error={errors.creditLimit?.message} hint="The most this customer can owe at any time.">
            <MoneyInput id="c-limit" placeholder="0.00" {...form.register('creditLimit')} aria-invalid={!!errors.creditLimit} />
          </FormField>
          <div className="rounded-lg border bg-muted/30 p-4">
            <p className="mb-3 text-sm font-medium">Customer login</p>
            <div className="grid gap-4 sm:grid-cols-2">
              <FormField id="c-email" label="Email" required error={errors.email?.message}>
                <Input id="c-email" type="email" autoComplete="off" {...form.register('email')} aria-invalid={!!errors.email} />
              </FormField>
              <FormField id="c-password" label="Initial password" required error={errors.password?.message} hint={PASSWORD_HINT}>
                <PasswordInput id="c-password" autoComplete="new-password" {...form.register('password')} aria-invalid={!!errors.password} />
              </FormField>
            </div>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => close(false)} disabled={form.formState.isSubmitting}>
              Cancel
            </Button>
            <Button type="submit" loading={form.formState.isSubmitting}>
              Register customer
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export function EditCustomerDialog({ customer, open, onOpenChange }: { customer: CustomerResponse; open: boolean; onOpenChange: (open: boolean) => void }) {
  const update = useUpdateCustomer(customer.customerId);
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<UpdateCustomerForm>({ resolver: zodResolver(updateCustomerSchema), values: { name: customer.name, phone: customer.phone } });
  const errors = form.formState.errors;

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    try {
      await update.mutateAsync(values);
      toast.success('Customer details updated');
      onOpenChange(false);
    } catch (error) {
      setFailure(applyServerError(error, form.setError, { phone: /phone/i, name: /name/i }));
    }
  });

  return (
    <Dialog open={open} onOpenChange={(next) => !form.formState.isSubmitting && onOpenChange(next)}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Edit customer</DialogTitle>
          <DialogDescription>Update the name and phone number.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
          <FormField id="e-name" label="Full name" required error={errors.name?.message}>
            <Input id="e-name" {...form.register('name')} aria-invalid={!!errors.name} />
          </FormField>
          <FormField id="e-phone" label="Phone" required error={errors.phone?.message}>
            <Input id="e-phone" type="tel" inputMode="tel" maxLength={PHONE_MAX_LENGTH} {...form.register('phone')} aria-invalid={!!errors.phone} />
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)} disabled={form.formState.isSubmitting}>
              Cancel
            </Button>
            <Button type="submit" loading={form.formState.isSubmitting}>
              Save changes
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export function CreditLimitDialog({ customer, open, onOpenChange }: { customer: CustomerResponse; open: boolean; onOpenChange: (open: boolean) => void }) {
  const setLimit = useSetCreditLimit(customer.customerId);
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<CreditLimitForm>({ resolver: zodResolver(creditLimitSchema), values: { creditLimit: customer.creditLimit.toFixed(2) } });
  const errors = form.formState.errors;

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    const next = Number(values.creditLimit);
    if (next === customer.creditLimit) {
      onOpenChange(false);
      return;
    }
    try {
      const updated = await setLimit.mutateAsync(next);
      toast.success('Credit limit updated', { description: `New limit ${formatMoney(updated.creditLimit)}. The change is recorded in the credit-limit history.` });
      onOpenChange(false);
    } catch (error) {
      setFailure(applyServerError(error, form.setError, { creditLimit: /limit/i }));
    }
  });

  return (
    <Dialog open={open} onOpenChange={(next) => !form.formState.isSubmitting && onOpenChange(next)}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Change credit limit</DialogTitle>
          <DialogDescription>
            Current limit {formatMoney(customer.creditLimit)}, outstanding {formatMoney(customer.outstanding)}. A limit below the outstanding balance is allowed; new sales are then refused.
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
          <FormField id="limit" label="New credit limit" required error={errors.creditLimit?.message}>
            <MoneyInput id="limit" {...form.register('creditLimit')} aria-invalid={!!errors.creditLimit} autoFocus />
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)} disabled={form.formState.isSubmitting}>
              Cancel
            </Button>
            <Button type="submit" loading={form.formState.isSubmitting}>
              Save limit
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
