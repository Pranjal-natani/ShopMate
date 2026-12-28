import { zodResolver } from '@hookform/resolvers/zod';
import { LogIn } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { InlineAlert } from '@/components/feedback/States';
import { FormField, PasswordInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { HOME_BY_ROLE, LOGGED_OUT_MESSAGE, SESSION_END_MESSAGES, useAuth } from '@/contexts/auth-context';
import AuthLayout from '@/layouts/AuthLayout';
import { loginSchema, type LoginForm } from '@/schemas/forms';
import type { Role } from '@/types/api';
import { ApiError, errorMessage } from '@/utils/errors';

const ROLE_PREFIX: Record<Role, string> = { ADMIN: '/admin', SHOPKEEPER: '/shop', STAFF: '/staff', CUSTOMER: '/me' };

/** How long the "invalid credentials" and "logged out" messages stay visible. */
const NOTICE_MS = 3000;

/** The page ProtectedRoute sent the user away from. History state can hold anything, so only a string is accepted. */
function requestedPage(state: unknown): string | undefined {
  if (typeof state !== 'object' || state === null) return undefined;
  const { from } = state as { from?: unknown };
  return typeof from === 'string' ? from : undefined;
}

/** The "logged out" confirmation disappears on its own after a few seconds. */
function useLoggedOutNotice(loggedOut: boolean): boolean {
  const [expired, setExpired] = useState(false);
  useEffect(() => {
    if (!loggedOut) return;
    const timer = setTimeout(() => setExpired(true), NOTICE_MS);
    return () => clearTimeout(timer);
  }, [loggedOut]);
  return loggedOut && !expired;
}

export default function LoginPage() {
  const { status, role, mustChangePassword, sessionEnded, loggedOut, login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const from = requestedPage(location.state);
  const [failure, setFailure] = useState<string | null>(null);
  const showLoggedOut = useLoggedOutNotice(loggedOut);
  const form = useForm<LoginForm>({ resolver: zodResolver(loginSchema), defaultValues: { email: '', password: '' } });
  const errors = form.formState.errors;

  useEffect(() => {
    document.title = 'Log in · ShopMate';
  }, []);

  useEffect(() => {
    if (!failure) return;
    const timer = setTimeout(() => setFailure(null), NOTICE_MS);
    return () => clearTimeout(timer);
  }, [failure]);

  if (status === 'authenticated' && role) {
    return <Navigate to={mustChangePassword ? '/change-password' : HOME_BY_ROLE[role]} replace />;
  }

  const onSubmit = form.handleSubmit(async (values) => {
    setFailure(null);
    try {
      const signedInRole = await login(values.email, values.password);
      // Return to the requested page only when it belongs to the logged-in role.
      const target = from && from.startsWith(ROLE_PREFIX[signedInRole]) ? from : HOME_BY_ROLE[signedInRole];
      navigate(target, { replace: true });
    } catch (error) {
      form.reset({ email: '', password: '' });
      form.setFocus('email');
      setFailure(error instanceof ApiError && error.status === 401 ? 'Invalid email or password.' : errorMessage(error));
    }
  });

  return (
    <AuthLayout>
      <h1 className="text-2xl font-semibold tracking-tight">Log in</h1>

      {failure ? (
        <InlineAlert variant="danger" className="mt-6">
          {failure}
        </InlineAlert>
      ) : sessionEnded ? (
        <InlineAlert variant="warning" className="mt-6" title={SESSION_END_MESSAGES[sessionEnded].title}>
          {SESSION_END_MESSAGES[sessionEnded].detail}
        </InlineAlert>
      ) : (
        showLoggedOut && (
          <InlineAlert variant="success" className="mt-6">
            {LOGGED_OUT_MESSAGE}
          </InlineAlert>
        )
      )}

      <form onSubmit={onSubmit} className="mt-6 space-y-4" noValidate>
        <FormField id="email" label="Email" error={errors.email?.message}>
          <Input id="email" type="email" autoComplete="username" autoFocus {...form.register('email')} aria-invalid={!!errors.email} />
        </FormField>
        <FormField id="password" label="Password" error={errors.password?.message}>
          <PasswordInput id="password" autoComplete="current-password" {...form.register('password')} aria-invalid={!!errors.password} />
        </FormField>
        <Button type="submit" className="w-full" size="lg" loading={form.formState.isSubmitting}>
          {!form.formState.isSubmitting && <LogIn />} Log in
        </Button>
      </form>
    </AuthLayout>
  );
}
