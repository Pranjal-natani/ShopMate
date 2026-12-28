import { AlertTriangle, BellRing, CalendarClock, CheckCheck, PencilLine, ReceiptText, Undo2, Wallet } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';
import { LinkButton } from '@/components/common/LinkButton';
import { PageHeader } from '@/components/common/PageHeader';
import { NotificationTypeBadge } from '@/components/common/StatusBadges';
import { EmptyState, ErrorState, TableSkeleton } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useMarkAllNotificationsRead, useMarkNotificationRead, useNotifications } from '@/features/notifications/hooks';
import { cn } from '@/lib/utils';
import type { NotificationResponse, NotificationType } from '@/types/api';
import { errorMessage } from '@/utils/errors';
import { formatDateTime } from '@/utils/format';
import { friendlyNotificationMessage, saleRef } from '@/utils/reference';

const ICONS: Record<NotificationType, { icon: typeof BellRing; tone: string }> = {
  SALE_RECORDED: { icon: ReceiptText, tone: 'bg-blue-50 text-blue-700' },
  PAYMENT_RECORDED: { icon: Wallet, tone: 'bg-emerald-50 text-emerald-700' },
  DUE_SOON: { icon: CalendarClock, tone: 'bg-amber-50 text-amber-700' },
  OVERDUE: { icon: AlertTriangle, tone: 'bg-red-50 text-red-700' },
  SALE_CORRECTED: { icon: PencilLine, tone: 'bg-amber-50 text-amber-700' },
  PAYMENT_REVERSED: { icon: Undo2, tone: 'bg-red-50 text-red-700' },
};

export default function NotificationsPage() {
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [open, setOpen] = useState<NotificationResponse | null>(null);
  const query = useNotifications(unreadOnly);
  const markRead = useMarkNotificationRead();
  const markAll = useMarkAllNotificationsRead();
  const unreadCount = (query.data ?? []).filter((item) => !item.isRead).length;

  const [markError, setMarkError] = useState<string | null>(null);

  const markAsRead = (notification: NotificationResponse) => {
    setMarkError(null);
    markRead.mutate(notification.notificationId, {
      onSuccess: (updated) => setOpen((current) => (current?.notificationId === updated.notificationId ? updated : current)),
      onError: (error) => setMarkError(errorMessage(error)),
    });
  };

  const openNotification = (notification: NotificationResponse) => {
    setOpen(notification);
    setMarkError(null);
    if (!notification.isRead) markAsRead(notification);
  };

  return (
    <>
      <PageHeader
        title="Notifications"
        description="Updates about your purchases, payments and due dates."
        breadcrumbs={[{ label: 'Dashboard', to: '/me' }, { label: 'Notifications' }]}
        actions={
          <Button
            variant="outline"
            disabled={unreadCount === 0}
            loading={markAll.isPending}
            onClick={() =>
              markAll.mutate(undefined, {
                onSuccess: (result) => toast.success(`${result.markedAsRead} notification${result.markedAsRead === 1 ? '' : 's'} marked as read`),
                onError: (error) => toast.error(errorMessage(error)),
              })
            }
          >
            <CheckCheck /> Mark all as read
          </Button>
        }
      />
      <Tabs value={unreadOnly ? 'unread' : 'all'} onValueChange={(value) => setUnreadOnly(value === 'unread')} className="mb-4">
        <TabsList>
          <TabsTrigger value="all">All</TabsTrigger>
          <TabsTrigger value="unread">Unread</TabsTrigger>
        </TabsList>
      </Tabs>
      <Card>
        {query.isPending ? (
          <TableSkeleton columns={2} />
        ) : query.isError ? (
          <ErrorState error={query.error} onRetry={() => query.refetch()} />
        ) : query.data.length === 0 ? (
          <EmptyState icon={<BellRing className="size-5" />} title={unreadOnly ? 'No unread notifications' : 'No notifications yet'} />
        ) : (
          <ul className="divide-y">
            {query.data.map((notification) => {
              const { icon: Icon, tone } = ICONS[notification.type];
              return (
                <li key={notification.notificationId}>
                  <button type="button" onClick={() => openNotification(notification)} className={cn('flex w-full items-start gap-3 px-4 py-3 text-left hover:bg-muted/40 focus-visible:bg-muted/40 focus-visible:outline-none', !notification.isRead && 'bg-primary/[0.03]')}>
                    <span className={cn('mt-0.5 flex size-9 shrink-0 items-center justify-center rounded-full', tone)}>
                      <Icon className="size-4" />
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="flex flex-wrap items-center gap-2">
                        <NotificationTypeBadge type={notification.type} />
                        <span className="text-xs text-muted-foreground">{formatDateTime(notification.createdAt)}</span>
                      </span>
                      <span className={cn('mt-1 block text-sm', !notification.isRead && 'font-medium')}>{friendlyNotificationMessage(notification.message)}</span>
                    </span>
                    {!notification.isRead && <span className="mt-2 size-2 shrink-0 rounded-full bg-primary" aria-label="Unread" />}
                  </button>
                </li>
              );
            })}
          </ul>
        )}
      </Card>

      <Dialog open={open !== null} onOpenChange={(next) => !next && setOpen(null)}>
        <DialogContent>
          {open && (
            <>
              <DialogHeader>
                <DialogTitle className="flex items-center gap-2">
                  <NotificationTypeBadge type={open.type} />
                </DialogTitle>
                <DialogDescription>{formatDateTime(open.createdAt)}</DialogDescription>
              </DialogHeader>
              <p className="text-sm">{friendlyNotificationMessage(open.message)}</p>
              {open.isRead ? (
                <p className="text-xs text-muted-foreground">Read {formatDateTime(open.readAt)}</p>
              ) : markError ? (
                <div role="alert" className="flex flex-wrap items-center gap-2 text-xs text-destructive">
                  Could not mark as read: {markError}
                  <Button size="sm" variant="outline" onClick={() => markAsRead(open)} loading={markRead.isPending}>
                    Try again
                  </Button>
                </div>
              ) : (
                <p className="text-xs text-muted-foreground" aria-live="polite">
                  {markRead.isPending ? 'Marking as read…' : 'Unread'}
                </p>
              )}
              <DialogFooter>
                {open.saleId !== null && (
                  <LinkButton to={`/me/purchases/${open.saleId}`} variant="outline">
                    View {saleRef(open.saleId)}
                  </LinkButton>
                )}
                {open.paymentId !== null && (
                  <LinkButton to="/me/payments" variant="outline">
                    View payments
                  </LinkButton>
                )}
                <Button onClick={() => setOpen(null)}>Close</Button>
              </DialogFooter>
            </>
          )}
        </DialogContent>
      </Dialog>
    </>
  );
}
