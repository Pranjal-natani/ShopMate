import { Compass } from 'lucide-react';
import { useEffect } from 'react';
import { Link } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { HOME_BY_ROLE, useAuth } from '@/contexts/auth-context';

export default function NotFoundPage() {
  const { role } = useAuth();
  useEffect(() => {
    document.title = 'Page not found · ShopMate';
  }, []);
  return (
    <div className="flex min-h-[70vh] flex-col items-center justify-center px-4 text-center">
      <div className="mb-4 flex size-14 items-center justify-center rounded-full bg-muted text-muted-foreground">
        <Compass className="size-7" />
      </div>
      <p className="text-sm font-semibold text-primary">404</p>
      <h1 className="mt-1 text-2xl font-semibold">Page not found</h1>
      <p className="mt-2 max-w-md text-sm text-muted-foreground">The page you are looking for does not exist or has moved.</p>
      <Button asChild className="mt-6">
        <Link to={role ? HOME_BY_ROLE[role] : '/login'}>{role ? 'Go to my dashboard' : 'Go to login'}</Link>
      </Button>
    </div>
  );
}
