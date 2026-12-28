import { Outlet } from 'react-router-dom';
import { useAuth } from '@/contexts/auth-context';
import ForbiddenPage from '@/pages/errors/ForbiddenPage';
import type { Role } from '@/types/api';

export function RoleRoute({ roles }: { roles: Role[] }) {
  const { role } = useAuth();
  if (!role || !roles.includes(role)) return <ForbiddenPage />;
  return <Outlet />;
}
