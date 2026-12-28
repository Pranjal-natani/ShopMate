import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { toast } from 'sonner';
import { InlineAlert } from '@/components/feedback/States';
import { FormField } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { profileSchema, type ProfileForm } from '@/schemas/forms';
import type { UserResponse } from '@/types/api';
import { applyServerError } from '@/utils/formErrors';

/** Edits a login account's full name and email (Shopkeeper by the Admin, Staff by the Shopkeeper). */
export function EditAccountDialog({
  account,
  title,
  open,
  onOpenChange,
  onSave,
}: {
  account: UserResponse;
  title: string;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onSave: (values: ProfileForm) => Promise<UserResponse>;
}) {
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<ProfileForm>({ resolver: zodResolver(profileSchema), values: { fullName: account.fullName, email: account.email } });
  const errors = form.formState.errors;

  const close = (next: boolean) => {
    if (form.formState.isSubmitting) return;
    if (!next) setFailure(null);
    onOpenChange(next);
  };

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    try {
      const saved = await onSave(values);
      toast.success('Account details updated', {
        description: saved.email === account.email ? undefined : `${saved.fullName} now logs in with ${saved.email}.`,
      });
      onOpenChange(false);
    } catch (error) {
      setFailure(applyServerError(error, form.setError, { email: /email/i, fullName: /name/i }));
    }
  });

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>The email is used to log in. Current sessions stay signed in; the new email is used from the next login.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
          <FormField id="account-name" label="Full name" required error={errors.fullName?.message}>
            <Input id="account-name" {...form.register('fullName')} aria-invalid={!!errors.fullName} />
          </FormField>
          <FormField id="account-email" label="Email (used to log in)" required error={errors.email?.message}>
            <Input id="account-email" type="email" autoComplete="off" {...form.register('email')} aria-invalid={!!errors.email} />
          </FormField>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => close(false)} disabled={form.formState.isSubmitting}>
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
