import { Pencil, Store } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { DetailList } from '@/components/common/DetailList';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState, TableSkeleton } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { ShopDetailsForm } from '@/features/shop/ShopDetailsForm';
import { useShop } from '@/hooks/useShop';
import { formatDate } from '@/utils/format';

export default function AdminShopPage() {
  const shopQuery = useShop();
  const navigate = useNavigate();
  const [editing, setEditing] = useState(false);
  const shop = shopQuery.data;
  const breadcrumbs = [{ label: 'Dashboard', to: '/admin' }, { label: 'Shop profile' }];

  if (shopQuery.isPending) return <TableSkeleton />;
  if (shopQuery.isError) return <ErrorState error={shopQuery.error} onRetry={() => shopQuery.refetch()} />;

  if (!shop) {
    return (
      <>
        <PageHeader title="Add shop details" breadcrumbs={breadcrumbs} />
        <Card className="max-w-2xl">
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <Store className="size-4 text-primary" /> Shop details
            </CardTitle>
            <CardDescription>These details appear on reports and downloads.</CardDescription>
          </CardHeader>
          <CardContent>
            <ShopDetailsForm onDone={() => navigate('/admin/shopkeeper')} />
          </CardContent>
        </Card>
      </>
    );
  }

  return (
    <>
      <PageHeader
        title="Shop profile"
        breadcrumbs={breadcrumbs}
        actions={
          <Button variant="outline" onClick={() => setEditing(true)}>
            <Pencil /> Edit details
          </Button>
        }
      />
      <Card className="max-w-3xl">
        <CardHeader>
          <CardTitle>{shop.name}</CardTitle>
        </CardHeader>
        <CardContent>
          <DetailList
            items={[
              { label: 'Address', value: shop.address || '—' },
              { label: 'Phone', value: shop.phone || '—' },
              { label: 'Time zone', value: shop.timeZone },
              { label: 'Initialized on', value: formatDate(shop.initializedOn) },
            ]}
          />
        </CardContent>
      </Card>

      <Dialog open={editing} onOpenChange={setEditing}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Edit shop details</DialogTitle>
            <DialogDescription>The time zone and initialization date cannot be changed.</DialogDescription>
          </DialogHeader>
          <ShopDetailsForm shop={shop} onDone={() => setEditing(false)} onCancel={() => setEditing(false)} />
        </DialogContent>
      </Dialog>
    </>
  );
}
