import { Badge } from '@/components/ui/badge';
import type { CustomerStatus, DueStatus, NotificationType, PaymentMethod, SaleStatus } from '@/types/api';

export function CustomerStatusBadge({ status }: { status: CustomerStatus }) {
  const map = {
    ACTIVE: { label: 'Active', variant: 'success' },
    BLOCKED: { label: 'Blocked', variant: 'danger' },
    INACTIVE: { label: 'Inactive', variant: 'neutral' },
  } as const;
  const { label, variant } = map[status];
  return <Badge variant={variant}>{label}</Badge>;
}

export function SaleStatusBadge({ status, isOverdue = false }: { status: SaleStatus; isOverdue?: boolean }) {
  if (isOverdue && status !== 'PAID') return <Badge variant="danger">Overdue</Badge>;
  const map = {
    PAID: { label: 'Paid', variant: 'success' },
    PARTIALLY_PAID: { label: 'Partly paid', variant: 'warning' },
    UNPAID: { label: 'Pending', variant: 'neutral' },
  } as const;
  const { label, variant } = map[status];
  return <Badge variant={variant}>{label}</Badge>;
}

export function DueStatusBadge({ status }: { status: DueStatus }) {
  const map = {
    PAID: { label: 'Paid', variant: 'success' },
    UPCOMING: { label: 'Upcoming', variant: 'default' },
    DUE_SOON: { label: 'Due soon', variant: 'warning' },
    OVERDUE: { label: 'Overdue', variant: 'danger' },
  } as const;
  const { label, variant } = map[status];
  return <Badge variant={variant}>{label}</Badge>;
}

export function ActiveBadge({ isActive, activeLabel = 'Active', inactiveLabel = 'Inactive' }: { isActive: boolean; activeLabel?: string; inactiveLabel?: string }) {
  return <Badge variant={isActive ? 'success' : 'neutral'}>{isActive ? activeLabel : inactiveLabel}</Badge>;
}

export function PaymentMethodBadge({ method }: { method: PaymentMethod }) {
  return <Badge variant={method === 'CASH' ? 'success' : 'default'}>{method === 'CASH' ? 'Cash' : 'UPI'}</Badge>;
}

/** A payment that was reversed: kept in the history but no longer counted. */
export function ReversedBadge() {
  return <Badge variant="danger">Reversed</Badge>;
}

/** A sale whose items or prices were corrected after it was recorded. */
export function CorrectedBadge({ count }: { count: number }) {
  if (count <= 0) return null;
  return <Badge variant="warning">{count === 1 ? 'Corrected' : `Corrected ${count}×`}</Badge>;
}

const NOTIFICATION_LABELS: Record<NotificationType, string> = {
  SALE_RECORDED: 'Purchase recorded',
  PAYMENT_RECORDED: 'Payment recorded',
  DUE_SOON: 'Payment due soon',
  OVERDUE: 'Payment overdue',
  SALE_CORRECTED: 'Purchase corrected',
  PAYMENT_REVERSED: 'Payment reversed',
};

export function NotificationTypeBadge({ type }: { type: NotificationType }) {
  const variant = {
    SALE_RECORDED: 'default',
    PAYMENT_RECORDED: 'success',
    DUE_SOON: 'warning',
    OVERDUE: 'danger',
    SALE_CORRECTED: 'warning',
    PAYMENT_REVERSED: 'danger',
  } as const;
  return <Badge variant={variant[type]}>{NOTIFICATION_LABELS[type]}</Badge>;
}
