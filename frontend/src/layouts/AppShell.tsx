import { Bell, ChevronDown, KeyRound, LogOut, Menu, UserCircle } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { LogoMark } from '@/components/common/Logo';
import { RouteErrorBoundary } from '@/components/feedback/ErrorBoundary';
import { SessionExpiryWarning } from '@/components/feedback/SessionExpiryWarning';
import { Button } from '@/components/ui/button';
import { Dialog, DialogDescription, DialogTitle, SheetContent } from '@/components/ui/dialog';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { ROLE_LABELS, useAuth } from '@/contexts/auth-context';
import { useNotifications } from '@/features/notifications/hooks';
import { useShop } from '@/hooks/useShop';
import { cn } from '@/lib/utils';
import type { NavSection } from '@/layouts/navigation';
import { initials } from '@/utils/format';

/** The most specific navigation target that contains the current path (so /sales/new does not also light up /sales). */
function activeTarget(sections: NavSection[], pathname: string): string | null {
  let best: string | null = null;
  for (const item of sections.flatMap((section) => section.items)) {
    const matches = item.end ? pathname === item.to : pathname === item.to || pathname.startsWith(`${item.to}/`);
    if (matches && (best === null || item.to.length > best.length)) best = item.to;
  }
  return best;
}

/**
 * Sidebar: brand and shop name, then the navigation. The navigation area is the only part that scrolls
 * (`min-h-0` lets a flex child shrink below its content so `overflow-y-auto` can take effect).
 */
function Sidebar({ sections, onNavigate }: { sections: NavSection[]; onNavigate?: () => void }) {
  const { data: shop } = useShop();
  const { pathname } = useLocation();
  const active = activeTarget(sections, pathname);
  return (
    <div className="flex h-full min-h-0 flex-col bg-sidebar text-sidebar-foreground">
      <div className="flex h-16 shrink-0 items-center gap-3 border-b border-sidebar-border px-5">
        <LogoMark />
        <div className="min-w-0 leading-tight">
          <p className="text-base font-bold tracking-tight text-white">ShopMate</p>
          <p className="truncate text-xs text-sidebar-muted">{shop?.name ?? 'Shop Credit Management'}</p>
        </div>
      </div>
      <nav className="sidebar-scroll min-h-0 flex-1 space-y-6 overflow-y-auto overscroll-contain px-3 py-5" aria-label="Main navigation">
        {sections.map((section, index) => (
          <div key={section.title ?? index}>
            {section.title && <p className="mb-2 px-3 text-xs font-semibold tracking-wider text-sidebar-muted uppercase">{section.title}</p>}
            <ul className="space-y-1">
              {section.items.map((item) => (
                <li key={item.to}>
                  <Link
                    to={item.to}
                    onClick={onNavigate}
                    aria-current={active === item.to ? 'page' : undefined}
                    className={cn(
                      'flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-medium transition-colors',
                      active === item.to ? 'bg-primary text-white shadow-sm' : 'text-sidebar-foreground/85 hover:bg-sidebar-accent hover:text-white',
                    )}
                  >
                    <item.icon className="size-[18px] shrink-0" aria-hidden />
                    {item.label}
                  </Link>
                </li>
              ))}
            </ul>
          </div>
        ))}
      </nav>
    </div>
  );
}

function NotificationBell({ to }: { to: string }) {
  const { data } = useNotifications(true, { refetchInterval: 60_000 });
  const unread = data?.length ?? 0;
  return (
    <Button variant="ghost" size="icon" asChild className="relative">
      <Link to={to} aria-label={unread > 0 ? `Notifications, ${unread} unread` : 'Notifications'}>
        <Bell className="size-5" />
        {unread > 0 && (
          <span className="absolute top-1 right-1 flex min-w-4 items-center justify-center rounded-full bg-destructive px-1 text-[10px] leading-4 font-semibold text-white">
            {unread > 99 ? '99+' : unread}
          </span>
        )}
      </Link>
    </Button>
  );
}

function UserMenu({ accountPath }: { accountPath: string }) {
  const { user, role, logout } = useAuth();
  const navigate = useNavigate();
  const [loggingOut, setLoggingOut] = useState(false);
  if (!user || !role) return null;

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <button className="flex items-center gap-2 rounded-lg px-2 py-1.5 text-left outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring/40" aria-label="Account menu">
          <span className="flex size-8 items-center justify-center rounded-full bg-primary/10 text-xs font-semibold text-primary">{initials(user.fullName)}</span>
          <span className="hidden min-w-0 leading-tight sm:block">
            <span className="block max-w-40 truncate text-sm font-medium">{user.fullName}</span>
            <span className="block text-xs text-muted-foreground">{ROLE_LABELS[role]}</span>
          </span>
          <ChevronDown className="hidden size-4 text-muted-foreground sm:block" />
        </button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-60">
        <DropdownMenuLabel>
          <p className="truncate font-medium">{user.fullName}</p>
          <p className="truncate text-xs font-normal text-muted-foreground">{user.email}</p>
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuItem onSelect={() => navigate(accountPath)}>
          <UserCircle /> My account
        </DropdownMenuItem>
        <DropdownMenuItem onSelect={() => navigate('/change-password')}>
          <KeyRound /> Change password
        </DropdownMenuItem>
        <DropdownMenuSeparator />
        <DropdownMenuItem
          variant="destructive"
          disabled={loggingOut}
          onSelect={async () => {
            setLoggingOut(true);
            await logout();
            navigate('/login', { replace: true });
          }}
        >
          <LogOut /> Log out
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

export function AppShell({ sections, accountPath, notificationsPath }: { sections: NavSection[]; accountPath: string; notificationsPath?: string }) {
  const [drawerOpen, setDrawerOpen] = useState(false);
  const { pathname } = useLocation();
  const { data: shop } = useShop();

  useEffect(() => {
    window.scrollTo({ top: 0 });
  }, [pathname]);

  return (
    <div className="flex min-h-dvh">
      <aside className="fixed inset-y-0 left-0 z-30 hidden h-dvh w-64 lg:block">
        <Sidebar sections={sections} />
      </aside>

      <Dialog open={drawerOpen} onOpenChange={setDrawerOpen}>
        <SheetContent className="h-dvh lg:hidden">
          <DialogTitle className="sr-only">Navigation</DialogTitle>
          <DialogDescription className="sr-only">Main navigation links</DialogDescription>
          <Sidebar sections={sections} onNavigate={() => setDrawerOpen(false)} />
        </SheetContent>
      </Dialog>

      <div className="flex min-w-0 flex-1 flex-col lg:pl-64">
        <header className="sticky top-0 z-20 flex h-16 items-center gap-3 border-b bg-card/95 px-4 backdrop-blur sm:px-6">
          <Button variant="ghost" size="icon" className="lg:hidden" onClick={() => setDrawerOpen(true)} aria-label="Open navigation">
            <Menu className="size-5" />
          </Button>
          <div className="min-w-0 flex-1">
            <p className="truncate text-sm font-semibold text-foreground">{shop?.name ?? 'ShopMate'}</p>
          </div>
          {notificationsPath && <NotificationBell to={notificationsPath} />}
          <UserMenu accountPath={accountPath} />
        </header>
        <SessionExpiryWarning />
        <main className="mx-auto w-full max-w-7xl flex-1 px-4 py-6 sm:px-6 lg:px-8 lg:py-8">
          <RouteErrorBoundary>
            <Outlet />
          </RouteErrorBoundary>
        </main>
      </div>
    </div>
  );
}
