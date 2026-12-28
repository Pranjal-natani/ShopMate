import { AppShell } from '@/layouts/AppShell';
import { STAFF_NAV } from '@/layouts/navigation';

export default function StaffLayout() {
  return <AppShell sections={STAFF_NAV} accountPath="/staff/account" />;
}
