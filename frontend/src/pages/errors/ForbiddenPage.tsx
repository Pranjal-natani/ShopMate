import { ShieldX } from 'lucide-react';
import { Link } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { HOME_BY_ROLE, useAuth } from '@/contexts/auth-context';

export default function ForbiddenPage() {
  const { role } = useAuth();
  return (
    <div className="flex min-h-[70vh] flex-col items-center justify-center px-4 text-center">
      <div className="mb-4 flex size-14 items-center justify-center rounded-full bg-red-50 text-destructive">
        <ShieldX className="size-7" />
      </div>
      <p className="text-sm font-semibold text-destructive">403 · Access denied</p>
      <h1 className="mt-1 text-2xl font-semibold">You don't have access to this page</h1>
      <p className="mt-2 max-w-md text-sm text-muted-foreground">Your account role does not include this area of ShopMate.</p>
      <Button asChild className="mt-6">
        <Link to={role ? HOME_BY_ROLE[role] : '/login'}>Go to my dashboard</Link>
      </Button>
    </div>
  );
}
