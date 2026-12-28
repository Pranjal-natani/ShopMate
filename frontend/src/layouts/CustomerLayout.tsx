import { AppShell } from '@/layouts/AppShell';
import { CUSTOMER_NAV } from '@/layouts/navigation';

export default function CustomerLayout() {
  return <AppShell sections={CUSTOMER_NAV} accountPath="/me/profile" notificationsPath="/me/notifications" />;
}
