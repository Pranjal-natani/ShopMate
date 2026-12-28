import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { KeyRound, MoreHorizontal, Pencil, Power, PowerOff, UserPlus } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { DetailList } from '@/components/common/DetailList';
import { PageHeader } from '@/components/common/PageHeader';
import { SearchInput } from '@/components/common/SearchInput';
import { ActiveBadge } from '@/components/common/StatusBadges';
import { InlineAlert } from '@/components/feedback/States';
import { AccountForm } from '@/components/forms/AccountForm';
import { EditAccountDialog } from '@/components/forms/EditAccountDialog';
import { ResetPasswordDialog } from '@/components/forms/ResetPasswordDialog';
import { DataTable } from '@/components/tables/DataTable';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuTrigger } from '@/components/ui/dropdown-menu';
import { NativeSelect } from '@/components/ui/input';
import { queryKeys } from '@/hooks/queryKeys';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import { staffService, type StaffFilter } from '@/services/staffService';
import type { UpdateUserProfileRequest, UserResponse } from '@/types/api';
import { errorMessage } from '@/utils/errors';
import { formatDateTime } from '@/utils/format';

type ActiveFilter = 'all' | 'active' | 'inactive';

export default function StaffPage() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  const [active, setActive] = useState<ActiveFilter>('all');
  const debounced = useDebouncedValue(search.trim(), 300);
  const filter: StaffFilter = { search: debounced || undefined, isActive: active === 'all' ? undefined : active === 'active' };
  const query = useQuery({ queryKey: queryKeys.staff.list(filter), queryFn: () => staffService.list(filter) });
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<UserResponse | null>(null);
  const [toggling, setToggling] = useState<UserResponse | null>(null);
  const [resetting, setResetting] = useState<UserResponse | null>(null);
  const [editing, setEditing] = useState<UserResponse | null>(null);

  // The dialog shows the account as currently stored (GET /api/shop/staff/{id}), not only the list row.
  const detail = useQuery({
    queryKey: queryKeys.staff.detail(viewing?.id ?? 0),
    queryFn: () => staffService.get(viewing?.id ?? 0),
    enabled: viewing !== null,
  });
  const shown = viewing ? (detail.data?.id === viewing.id ? detail.data : viewing) : null;
  const refresh = () => queryClient.invalidateQueries({ queryKey: queryKeys.staff.all });
  const create = useMutation({ mutationFn: staffService.create, onSettled: refresh });
  const toggle = useMutation({ mutationFn: (account: UserResponse) => (account.isActive ? staffService.deactivate(account.id) : staffService.activate(account.id)), onSettled: refresh });
  const reset = useMutation({ mutationFn: ({ id, newPassword }: { id: number; newPassword: string }) => staffService.resetPassword(id, { newPassword }), onSettled: refresh });
  const update = useMutation({
    mutationFn: ({ id, request }: { id: number; request: UpdateUserProfileRequest }) => staffService.update(id, request),
    onSettled: refresh,
  });

  const saveDetails = async (account: UserResponse, request: UpdateUserProfileRequest) => {
    const updated = await update.mutateAsync({ id: account.id, request });
    if (viewing?.id === updated.id) setViewing(updated);
    return updated;
  };

  const confirmToggle = async () => {
    if (!toggling) return;
    try {
      const updated = await toggle.mutateAsync(toggling);
      toast.success(updated.isActive ? `${updated.fullName} can log in again` : `${updated.fullName} is blocked from logging in`);
      setToggling(null);
      if (viewing?.id === updated.id) setViewing(updated);
    } catch (error) {
      toast.error(errorMessage(error));
    }
  };

  const actionsFor = (account: UserResponse) => (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" size="icon" className="size-8" aria-label={`Actions for ${account.fullName}`} onClick={(event) => event.stopPropagation()}>
          <MoreHorizontal />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" onClick={(event) => event.stopPropagation()}>
        <DropdownMenuItem onSelect={() => setEditing(account)}>
          <Pencil /> Edit details
        </DropdownMenuItem>
        <DropdownMenuItem onSelect={() => setResetting(account)}>
          <KeyRound /> Reset password
        </DropdownMenuItem>
        <DropdownMenuSeparator />
        {account.isActive ? (
          <DropdownMenuItem variant="destructive" onSelect={() => setToggling(account)}>
            <PowerOff /> Block access
          </DropdownMenuItem>
        ) : (
          <DropdownMenuItem onSelect={() => setToggling(account)}>
            <Power /> Restore access
          </DropdownMenuItem>
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );

  return (
    <>
      <PageHeader
        title="Staff"
        description="Staff record credit sales and look up customer credit. They cannot record payments or change customers."
        breadcrumbs={[{ label: 'Dashboard', to: '/shop' }, { label: 'Staff' }]}
        actions={
          <Button onClick={() => setCreating(true)}>
            <UserPlus /> Add staff member
          </Button>
        }
      />
      <Card>
        <div className="flex flex-col gap-3 border-b p-4 sm:flex-row sm:items-center">
          <SearchInput value={search} onChange={setSearch} placeholder="Search name or email" label="Search staff" />
          <NativeSelect value={active} onChange={(event) => setActive(event.target.value as ActiveFilter)} className="sm:w-44" aria-label="Show accounts">
            <option value="all">All accounts</option>
            <option value="active">Active</option>
            <option value="inactive">Blocked</option>
          </NativeSelect>
        </div>
        <DataTable
          rows={query.data}
          rowKey={(account) => account.id}
          isLoading={query.isPending}
          error={query.error}
          onRetry={() => query.refetch()}
          emptyTitle={debounced || active !== 'all' ? 'No staff accounts match' : 'No staff accounts yet'}
          emptyDescription={!debounced && active === 'all' ? 'Add a staff member so they can record sales.' : undefined}
          onRowClick={setViewing}
          rowLabel={(account) => `View ${account.fullName}`}
          columns={[
            {
              key: 'name',
              header: 'Name',
              cell: (account) => (
                <div>
                  <p className="font-medium">{account.fullName}</p>
                  <p className="text-xs text-muted-foreground">{account.email}</p>
                </div>
              ),
            },
            {
              key: 'status',
              header: 'Account',
              cell: (account) => (
                <div className="flex flex-wrap gap-1">
                  <ActiveBadge isActive={account.isActive} inactiveLabel="Blocked" />
                  {account.isLockedOut && <Badge variant="danger">Locked</Badge>}
                </div>
              ),
            },
            { key: 'created', header: 'Created', hideOnMobile: true, cell: (account) => <span className="text-muted-foreground">{formatDateTime(account.createdAt)}</span> },
            { key: 'actions', header: <span className="sr-only">Actions</span>, align: 'right', cell: actionsFor },
          ]}
        />
      </Card>

      <Dialog open={creating} onOpenChange={(open) => !create.isPending && setCreating(open)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Add staff member</DialogTitle>
            <DialogDescription>Share the initial password privately. It is not shown again.</DialogDescription>
          </DialogHeader>
          <AccountForm
            idPrefix="staff"
            submitLabel="Create account"
            onCancel={() => setCreating(false)}
            onSubmit={async (values) => {
              const account = await create.mutateAsync(values);
              toast.success('Staff account created', { description: `${account.fullName} can now log in.` });
              setCreating(false);
            }}
          />
        </DialogContent>
      </Dialog>

      <Dialog open={viewing !== null} onOpenChange={(open) => !open && setViewing(null)}>
        <DialogContent>
          {shown && (
            <>
              <DialogHeader>
                <DialogTitle>{shown.fullName}</DialogTitle>
                <DialogDescription>{shown.email}</DialogDescription>
              </DialogHeader>
              {detail.isError && <InlineAlert variant="warning">Could not refresh this account: {errorMessage(detail.error)} Showing the list values.</InlineAlert>}
              <DetailList
                items={[
                  { label: 'Role', value: 'Staff' },
                  { label: 'Account', value: <ActiveBadge isActive={shown.isActive} inactiveLabel="Blocked" /> },
                  { label: 'Lockout', value: shown.isLockedOut ? 'Locked after failed attempts' : 'Not locked' },
                  { label: 'Created', value: formatDateTime(shown.createdAt) },
                ]}
              />
              <div className="flex flex-wrap justify-end gap-2">
                <Button variant="outline" onClick={() => setEditing(shown)}>
                  <Pencil /> Edit details
                </Button>
                <Button variant="outline" onClick={() => setResetting(shown)}>
                  <KeyRound /> Reset password
                </Button>
                {shown.isActive ? (
                  <Button variant="outline" className="text-destructive" onClick={() => setToggling(shown)}>
                    <PowerOff /> Block access
                  </Button>
                ) : (
                  <Button variant="success" onClick={() => setToggling(shown)}>
                    <Power /> Restore access
                  </Button>
                )}
              </div>
            </>
          )}
        </DialogContent>
      </Dialog>

      <ConfirmDialog
        open={toggling !== null}
        onOpenChange={(open) => !open && setToggling(null)}
        title={toggling?.isActive ? 'Block access?' : 'Restore access?'}
        description={
          toggling?.isActive
            ? `${toggling.fullName} will be logged out everywhere and cannot log in until access is restored.`
            : `${toggling?.fullName ?? ''} will be able to log in again.`
        }
        confirmLabel={toggling?.isActive ? 'Block access' : 'Restore access'}
        destructive={toggling?.isActive ?? false}
        loading={toggle.isPending}
        onConfirm={confirmToggle}
      />
      {editing && (
        <EditAccountDialog
          account={editing}
          title="Edit staff details"
          open
          onOpenChange={(open) => !open && setEditing(null)}
          onSave={(values) => saveDetails(editing, values)}
        />
      )}
      <ResetPasswordDialog
        open={resetting !== null}
        onOpenChange={(open) => !open && setResetting(null)}
        title="Reset staff password"
        description={`Sets a new password for ${resetting?.fullName ?? ''}, clears any lockout and logs them out everywhere.`}
        onSubmit={async (newPassword) => {
          if (!resetting) return;
          const updated = await reset.mutateAsync({ id: resetting.id, newPassword });
          toast.success('Password reset', { description: 'Share the new password with the staff member privately.' });
          if (viewing?.id === updated.id) setViewing(updated);
        }}
      />
    </>
  );
}
