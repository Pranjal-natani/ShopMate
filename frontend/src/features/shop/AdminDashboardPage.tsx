import { ArrowRight, Store, UserCog } from 'lucide-react';
import { Link } from 'react-router-dom';
import { DetailList } from '@/components/common/DetailList';
import { PageHeader } from '@/components/common/PageHeader';
import { ActiveBadge } from '@/components/common/StatusBadges';
import { CardsSkeleton, ErrorState } from '@/components/feedback/States';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { useShopkeeper } from '@/features/shop/hooks';
import { useShop } from '@/hooks/useShop';

export default function AdminDashboardPage() {
  const shopQuery = useShop();
  const shop = shopQuery.data;
  const shopkeeperQuery = useShopkeeper(!!shop);
  const shopkeeper = shopkeeperQuery.data;

  if (shopQuery.isPending) {
    return (
      <>
        <PageHeader title="Dashboard" />
        <CardsSkeleton count={2} />
      </>
    );
  }
  if (shopQuery.isError) return <ErrorState error={shopQuery.error} onRetry={() => shopQuery.refetch()} />;

  if (!shop) {
    return (
      <>
        <PageHeader title="Dashboard" />
        <Card className="max-w-2xl">
          <CardHeader>
            <CardTitle>Add your shop details</CardTitle>
            <CardDescription>Enter the shop name and contact details first. After that you can create the Shopkeeper account.</CardDescription>
          </CardHeader>
          <CardContent>
            <Button asChild>
              <Link to="/admin/shop">
                Add shop details <ArrowRight />
              </Link>
            </Button>
          </CardContent>
        </Card>
      </>
    );
  }

  return (
    <>
      <PageHeader title="Dashboard" description={shop.name} />
      <div className="grid gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader className="flex-row items-center justify-between gap-2">
            <CardTitle className="flex items-center gap-2">
              <Store className="size-4 text-primary" /> Shop profile
            </CardTitle>
            <Button asChild variant="ghost" size="sm">
              <Link to="/admin/shop">Manage</Link>
            </Button>
          </CardHeader>
          <CardContent>
            <DetailList
              columns={1}
              items={[
                { label: 'Shop name', value: shop.name },
                { label: 'Address', value: shop.address || '—' },
                { label: 'Phone', value: shop.phone || '—' },
              ]}
            />
          </CardContent>
        </Card>

        <Card>
          <CardHeader className="flex-row items-center justify-between gap-2">
            <CardTitle className="flex items-center gap-2">
              <UserCog className="size-4 text-primary" /> Shopkeeper
            </CardTitle>
            {shopkeeper && <ActiveBadge isActive={shopkeeper.isActive} inactiveLabel="Suspended" />}
          </CardHeader>
          <CardContent className="space-y-4">
            {shopkeeperQuery.isError ? (
              <ErrorState error={shopkeeperQuery.error} onRetry={() => shopkeeperQuery.refetch()} className="py-4" />
            ) : shopkeeper ? (
              <>
                <DetailList
                  columns={1}
                  items={[
                    { label: 'Name', value: shopkeeper.fullName },
                    { label: 'Email', value: shopkeeper.email },
                  ]}
                />
                {shopkeeper.isLockedOut && <Badge variant="danger">Locked after too many failed logins</Badge>}
                <Button asChild variant="outline" size="sm">
                  <Link to="/admin/shopkeeper">Manage account</Link>
                </Button>
              </>
            ) : (
              <>
                <p className="text-sm text-muted-foreground">The Shopkeeper account has not been created yet.</p>
                <Button asChild size="sm">
                  <Link to="/admin/shopkeeper">
                    Create Shopkeeper account <ArrowRight />
                  </Link>
                </Button>
              </>
            )}
          </CardContent>
        </Card>
      </div>
    </>
  );
}
