import { zodResolver } from '@hookform/resolvers/zod';
import { KeyRound, LogOut } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useNavigate } from 'react-router-dom';
import { toast } from 'sonner';
import { InlineAlert } from '@/components/feedback/States';
import { FormField, PasswordInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { HOME_BY_ROLE, useAuth } from '@/contexts/auth-context';
import AuthLayout from '@/layouts/AuthLayout';
import { PASSWORD_HINT } from '@/schemas/common';
import { changePasswordSchema, type ChangePasswordForm } from '@/schemas/forms';
import { errorMessage } from '@/utils/errors';

/** Own password change. Mandatory (no way around it) while the account must replace its initial password. */
export default function ChangePasswordPage() {
  const { user, role, mustChangePassword, changePassword, logout } = useAuth();
  const navigate = useNavigate();
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<ChangePasswordForm>({
    resolver: zodResolver(changePasswordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
  });
  const errors = form.formState.errors;

  useEffect(() => {
    document.title = 'Change password · ShopMate';
  }, []);

  // Navigation happens only after the server confirmed the change (never on a stale "submitted" flag).
  const onSubmit = form.handleSubmit(async (values) => {
    setFailure(null);
    let result;
    try {
      result = await changePassword(values.currentPassword, values.newPassword);
    } catch (error) {
      setFailure(errorMessage(error));
      form.resetField('currentPassword');
      return;
    }
    if (result === 'signed-in' && role) {
      toast.success('Password changed', { description: 'Your new password is active. Other devices were logged out.' });
      navigate(HOME_BY_ROLE[role], { replace: true });
    } else {
      toast.success('Password changed', { description: 'Log in with your new password.' });
      navigate('/login', { replace: true });
    }
  });

  return (
    <AuthLayout>
      <div className="mb-4 flex size-11 items-center justify-center rounded-full bg-primary/10 text-primary">
        <KeyRound className="size-5" />
      </div>
      <h1 className="text-2xl font-semibold tracking-tight">{mustChangePassword ? 'Set your own password' : 'Change password'}</h1>
      <p className="mt-1 text-sm text-muted-foreground">
        {mustChangePassword
          ? 'Your account was set up with a temporary password. Choose a new password before you continue.'
          : `Logged in as ${user?.email ?? ''}.`}
      </p>

      {mustChangePassword && (
        <InlineAlert variant="info" className="mt-6">
          This is required before you can view your account.
        </InlineAlert>
      )}
      {failure && (
        <InlineAlert variant="danger" className="mt-4">
          {failure}
        </InlineAlert>
      )}

      <form onSubmit={onSubmit} className="mt-6 space-y-4" noValidate>
        <FormField id="currentPassword" label={mustChangePassword ? 'Temporary password' : 'Current password'} error={errors.currentPassword?.message}>
          <PasswordInput id="currentPassword" autoComplete="current-password" autoFocus {...form.register('currentPassword')} aria-invalid={!!errors.currentPassword} />
        </FormField>
        <FormField id="newPassword" label="New password" error={errors.newPassword?.message} hint={PASSWORD_HINT}>
          <PasswordInput id="newPassword" autoComplete="new-password" {...form.register('newPassword')} aria-invalid={!!errors.newPassword} />
        </FormField>
        <FormField id="confirmPassword" label="Confirm new password" error={errors.confirmPassword?.message}>
          <PasswordInput id="confirmPassword" autoComplete="new-password" {...form.register('confirmPassword')} aria-invalid={!!errors.confirmPassword} />
        </FormField>
        <Button type="submit" className="w-full" size="lg" loading={form.formState.isSubmitting}>
          Change password
        </Button>
      </form>

      <div className="mt-6 flex items-center justify-between text-sm">
        {mustChangePassword || !role ? (
          <span />
        ) : (
          <Link to={HOME_BY_ROLE[role]} className="text-muted-foreground hover:text-foreground">
            Cancel
          </Link>
        )}
        <button
          type="button"
          className="inline-flex items-center gap-1.5 text-muted-foreground hover:text-foreground"
          onClick={async () => {
            await logout();
            navigate('/login', { replace: true });
          }}
        >
          <LogOut className="size-4" /> Log out
        </button>
      </div>
    </AuthLayout>
  );
}
