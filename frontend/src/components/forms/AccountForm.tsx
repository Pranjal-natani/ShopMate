import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { InlineAlert } from '@/components/feedback/States';
import { FormField, PasswordInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { PASSWORD_HINT } from '@/schemas/common';
import { accountSchema, type AccountForm as AccountFormValues } from '@/schemas/forms';
import { applyServerError } from '@/utils/formErrors';

export function AccountForm({
  submitLabel,
  onSubmit,
  onCancel,
  idPrefix,
}: {
  submitLabel: string;
  onSubmit: (values: AccountFormValues) => Promise<void>;
  onCancel?: () => void;
  idPrefix: string;
}) {
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<AccountFormValues>({ resolver: zodResolver(accountSchema), defaultValues: { fullName: '', email: '', password: '' } });
  const errors = form.formState.errors;

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    try {
      await onSubmit(values);
      form.reset();
    } catch (error) {
      setFailure(applyServerError(error, form.setError, { email: /email/i, password: /password|passwords/i, fullName: /name/i }));
    }
  });

  return (
    <form onSubmit={submit} className="space-y-4" noValidate>
      {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
      <FormField id={`${idPrefix}-name`} label="Full name" required error={errors.fullName?.message}>
        <Input id={`${idPrefix}-name`} autoComplete="off" {...form.register('fullName')} aria-invalid={!!errors.fullName} />
      </FormField>
      <FormField id={`${idPrefix}-email`} label="Email (used to log in)" required error={errors.email?.message}>
        <Input id={`${idPrefix}-email`} type="email" autoComplete="off" {...form.register('email')} aria-invalid={!!errors.email} />
      </FormField>
      <FormField id={`${idPrefix}-password`} label="Initial password" required error={errors.password?.message} hint={PASSWORD_HINT}>
        <PasswordInput id={`${idPrefix}-password`} autoComplete="new-password" {...form.register('password')} aria-invalid={!!errors.password} />
      </FormField>
      <div className="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
        {onCancel && (
          <Button type="button" variant="outline" onClick={onCancel} disabled={form.formState.isSubmitting}>
            Cancel
          </Button>
        )}
        <Button type="submit" loading={form.formState.isSubmitting}>
          {submitLabel}
        </Button>
      </div>
    </form>
  );
}
