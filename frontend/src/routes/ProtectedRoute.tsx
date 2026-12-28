import { Navigate, Outlet, useLocation } from 'react-router-dom';
import { PageLoader } from '@/components/feedback/States';
import { useAuth } from '@/contexts/auth-context';

/**
 * Requires a signed-in user. While the account must change its password, every page except the
 * password page redirects there (the API also returns 403 PASSWORD_CHANGE_REQUIRED).
 */
export function ProtectedRoute() {
  const { status, mustChangePassword } = useAuth();
  const location = useLocation();

  if (status === 'loading') return <PageLoader />;
  if (status === 'anonymous') {
    return <Navigate to="/login" replace state={{ from: `${location.pathname}${location.search}` }} />;
  }
  if (mustChangePassword && location.pathname !== '/change-password') {
    return <Navigate to="/change-password" replace />;
  }
  return <Outlet />;
}
