import { Clock } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { useAuth } from '@/contexts/auth-context';
import { formatRemaining } from '@/utils/format';

/** Warn this long before the token expires (there is no refresh token, so the user must log in again). */
const SESSION_WARNING_MS = 5 * 60_000;

/**
 * Banner shown during the last minutes of a session. After expiry the app returns to the login page and, once
 * logged in again, back to the page the user was on.
 */
export function SessionExpiryWarning() {
  const { expiresAt, logout } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [now, setNow] = useState(() => Date.now());
  const [dismissedFor, setDismissedFor] = useState<string | null>(null);

  useEffect(() => {
    if (!expiresAt) return;
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [expiresAt]);

  if (!expiresAt || dismissedFor === expiresAt) return null;
  const remaining = Date.parse(expiresAt) - now;
  if (remaining > SESSION_WARNING_MS || remaining <= 0) return null;

  const signInAgain = async () => {
    const from = `${location.pathname}${location.search}`;
    await logout();
    navigate('/login', { replace: true, state: { from } });
  };

  return (
    <div role="alert" className="border-b border-amber-200 bg-amber-50 px-4 py-2.5 text-sm text-amber-900 sm:px-6">
      <div className="mx-auto flex max-w-7xl flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
        <p className="flex items-center gap-2">
          <Clock className="size-4 shrink-0" aria-hidden />
          <span>
            Your session ends in <strong className="tabular">{formatRemaining(remaining)}</strong>. Finish or save your work. You will need to log in
            again.
          </span>
        </p>
        <div className="flex gap-2">
          <Button size="sm" variant="outline" className="bg-white" onClick={signInAgain}>
            Log in again now
          </Button>
          <Button size="sm" variant="ghost" onClick={() => setDismissedFor(expiresAt)}>
            Dismiss
          </Button>
        </div>
      </div>
    </div>
  );
}
