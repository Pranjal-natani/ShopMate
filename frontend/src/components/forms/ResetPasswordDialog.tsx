import { zodResolver } from '@hookform/resolvers/zod';
import { useState, type ReactNode } from 'react';
import { useForm } from 'react-hook-form';
import { InlineAlert } from '@/components/feedback/States';
import { FormField, PasswordInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { PASSWORD_HINT } from '@/schemas/common';
import { resetPasswordSchema, type ResetPasswordForm } from '@/schemas/forms';
import { applyServerError } from '@/utils/formErrors';

/** Sets a new password for another account. The password is never shown again after submitting. */
export function ResetPasswordDialog({
  open,
  onOpenChange,
  title,
  description,
  onSubmit,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description: ReactNode;
  onSubmit: (newPassword: string) => Promise<void>;
}) {
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<ResetPasswordForm>({ resolver: zodResolver(resetPasswordSchema), defaultValues: { newPassword: '', confirmPassword: '' } });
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
      await onSubmit(values.newPassword);
      form.reset();
      onOpenChange(false);
    } catch (error) {
      setFailure(applyServerError(error, form.setError, { newPassword: /password/i }));
    }
  });

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription asChild>
            <div>{description}</div>
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
          <FormField id="reset-new" label="New password" required error={errors.newPassword?.message} hint={PASSWORD_HINT}>
            <PasswordInput id="reset-new" autoComplete="new-password" {...form.register('newPassword')} aria-invalid={!!errors.newPassword} />
          </FormField>
          <FormField id="reset-confirm" label="Confirm new password" required error={errors.confirmPassword?.message}>
            <PasswordInput id="reset-confirm" autoComplete="new-password" {...form.register('confirmPassword')} aria-invalid={!!errors.confirmPassword} />
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => close(false)} disabled={form.formState.isSubmitting}>
              Cancel
            </Button>
            <Button type="submit" loading={form.formState.isSubmitting}>
              Set new password
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
