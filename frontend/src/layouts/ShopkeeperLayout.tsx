import { AppShell } from '@/layouts/AppShell';
import { SHOPKEEPER_NAV } from '@/layouts/navigation';

export default function ShopkeeperLayout() {
  return <AppShell sections={SHOPKEEPER_NAV} accountPath="/shop/account" />;
}
