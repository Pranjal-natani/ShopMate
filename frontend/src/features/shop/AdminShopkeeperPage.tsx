import { KeyRound, Pencil, Power, PowerOff, UserCog } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { toast } from 'sonner';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { DetailList } from '@/components/common/DetailList';
import { PageHeader } from '@/components/common/PageHeader';
import { ActiveBadge } from '@/components/common/StatusBadges';
import { ErrorState, InlineAlert, TableSkeleton } from '@/components/feedback/States';
import { AccountForm } from '@/components/forms/AccountForm';
import { ResetPasswordDialog } from '@/components/forms/ResetPasswordDialog';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from '@/components/ui/card';
import { EditAccountDialog } from '@/components/forms/EditAccountDialog';
import { useCreateShopkeeper, useShopkeeper, useShopkeeperActions } from '@/features/shop/hooks';
import { useShop } from '@/hooks/useShop';
import { errorMessage } from '@/utils/errors';
import { formatTimestampDate } from '@/utils/format';

export default function AdminShopkeeperPage() {
  const shopQuery = useShop();
  const shopReady = !!shopQuery.data;
  const shopkeeperQuery = useShopkeeper(shopReady);
  const create = useCreateShopkeeper();
  const actions = useShopkeeperActions();
  const [confirm, setConfirm] = useState<'activate' | 'deactivate' | null>(null);
  const [resetOpen, setResetOpen] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const breadcrumbs = [{ label: 'Dashboard', to: '/admin' }, { label: 'Shopkeeper' }];

  if (shopQuery.isPending || (shopReady && shopkeeperQuery.isPending)) return <TableSkeleton />;
  if (shopQuery.isError) return <ErrorState error={shopQuery.error} onRetry={() => shopQuery.refetch()} />;

  if (!shopReady) {
    return (
      <>
        <PageHeader title="Shopkeeper" breadcrumbs={breadcrumbs} />
        <InlineAlert variant="warning" title="Add the shop details first">
          The Shopkeeper account can be created after the shop details are saved.{' '}
          <Link to="/admin/shop" className="font-medium underline">
            Add shop details
          </Link>
        </InlineAlert>
      </>
    );
  }
  if (shopkeeperQuery.isError) return <ErrorState error={shopkeeperQuery.error} onRetry={() => shopkeeperQuery.refetch()} />;

  const shopkeeper = shopkeeperQuery.data;
  if (!shopkeeper) {
    return (
      <>
        <PageHeader title="Create the Shopkeeper account" breadcrumbs={breadcrumbs} />
        <Card className="max-w-2xl">
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <UserCog className="size-4 text-primary" /> Shopkeeper details
            </CardTitle>
            <CardDescription>The Shopkeeper manages customers, products, sales and payments. Share the initial password privately.</CardDescription>
          </CardHeader>
          <CardContent>
            <AccountForm
              idPrefix="shopkeeper"
              submitLabel="Create Shopkeeper"
              onSubmit={async (values) => {
                const account = await create.mutateAsync(values);
                toast.success('Shopkeeper account created', { description: `${account.fullName} can now log in.` });
              }}
            />
          </CardContent>
        </Card>
      </>
    );
  }

  const runToggle = async () => {
    const action = confirm === 'activate' ? actions.activate : actions.deactivate;
    try {
      await action.mutateAsync();
      toast.success(confirm === 'activate' ? 'Shopkeeper access restored' : 'Shopkeeper access suspended');
      setConfirm(null);
    } catch (error) {
      toast.error(errorMessage(error));
    }
  };

  return (
    <>
      <PageHeader title="Shopkeeper" breadcrumbs={breadcrumbs} description="Suspend or restore access, or set a new password." />
      <Card className="max-w-3xl">
        <CardHeader className="flex-row items-start justify-between gap-3">
          <div>
            <CardTitle>{shopkeeper.fullName}</CardTitle>
            <CardDescription>{shopkeeper.email}</CardDescription>
          </div>
          <ActiveBadge isActive={shopkeeper.isActive} inactiveLabel="Suspended" />
        </CardHeader>
        <CardContent className="space-y-4">
          <DetailList
            items={[
              { label: 'Account added', value: formatTimestampDate(shopkeeper.createdAt) },
              { label: 'Access', value: shopkeeper.isActive ? 'Can log in' : 'Suspended, cannot log in' },
            ]}
          />
          {shopkeeper.isLockedOut && (
            <InlineAlert variant="warning">The account is locked after too many failed logins. Setting a new password unlocks it.</InlineAlert>
          )}
        </CardContent>
        <CardFooter className="flex-wrap">
          {shopkeeper.isActive ? (
            <Button variant="outline" className="text-destructive" onClick={() => setConfirm('deactivate')}>
              <PowerOff /> Suspend access
            </Button>
          ) : (
            <Button variant="success" onClick={() => setConfirm('activate')}>
              <Power /> Restore access
            </Button>
          )}
          <Button variant="outline" onClick={() => setEditOpen(true)}>
            <Pencil /> Edit details
          </Button>
          <Button variant="outline" onClick={() => setResetOpen(true)}>
            <KeyRound /> Reset password
          </Button>
        </CardFooter>
      </Card>

      <ConfirmDialog
        open={confirm !== null}
        onOpenChange={(open) => !open && setConfirm(null)}
        title={confirm === 'activate' ? 'Restore access?' : 'Suspend access?'}
        description={
          confirm === 'activate'
            ? `${shopkeeper.fullName} will be able to log in again.`
            : `${shopkeeper.fullName} will be logged out everywhere and cannot log in until access is restored.`
        }
        confirmLabel={confirm === 'activate' ? 'Restore access' : 'Suspend access'}
        destructive={confirm === 'deactivate'}
        loading={actions.activate.isPending || actions.deactivate.isPending}
        onConfirm={runToggle}
      />
      <EditAccountDialog
        account={shopkeeper}
        title="Edit Shopkeeper details"
        open={editOpen}
        onOpenChange={setEditOpen}
        onSave={(values) => actions.update.mutateAsync(values)}
      />
      <ResetPasswordDialog
        open={resetOpen}
        onOpenChange={setResetOpen}
        title="Reset Shopkeeper password"
        description={`Sets a new password for ${shopkeeper.fullName}, clears any lock and logs them out everywhere.`}
        onSubmit={async (newPassword) => {
          await actions.resetPassword.mutateAsync(newPassword);
          toast.success('Password reset', { description: 'Share the new password with the Shopkeeper privately.' });
        }}
      />
    </>
  );
}
