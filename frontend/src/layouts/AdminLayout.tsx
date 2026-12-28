import { AppShell } from '@/layouts/AppShell';
import { ADMIN_NAV } from '@/layouts/navigation';

export default function AdminLayout() {
  return <AppShell sections={ADMIN_NAV} accountPath="/admin/account" />;
}
