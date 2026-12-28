import { KeyRound, ShieldCheck } from 'lucide-react';
import { Link } from 'react-router-dom';
import { DetailList } from '@/components/common/DetailList';
import { PageHeader } from '@/components/common/PageHeader';
import { ActiveBadge } from '@/components/common/StatusBadges';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { HOME_BY_ROLE, ROLE_LABELS, useAuth } from '@/contexts/auth-context';
import { formatDateTime, initials } from '@/utils/format';

export default function AccountPage() {
  const { user, role } = useAuth();
  if (!user || !role) return null;
  return (
    <>
      <PageHeader title="My account" breadcrumbs={[{ label: 'Dashboard', to: HOME_BY_ROLE[role] }, { label: 'My account' }]} />
      <div className="grid gap-6 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader className="flex-row items-center gap-4">
            <span className="flex size-12 items-center justify-center rounded-full bg-primary/10 text-base font-semibold text-primary">{initials(user.fullName)}</span>
            <div>
              <CardTitle>{user.fullName}</CardTitle>
              <CardDescription>{user.email}</CardDescription>
            </div>
          </CardHeader>
          <CardContent>
            <DetailList
              items={[
                { label: 'Role', value: ROLE_LABELS[role] },
                { label: 'Account', value: <ActiveBadge isActive={user.isActive} /> },
                { label: 'Account created', value: formatDateTime(user.createdAt) },
              ]}
            />
          </CardContent>
        </Card>
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <ShieldCheck className="size-4 text-success" /> Security
            </CardTitle>
            <CardDescription>Changing your password signs out all your other sessions.</CardDescription>
          </CardHeader>
          <CardContent>
            <Button asChild variant="outline" className="w-full">
              <Link to="/change-password">
                <KeyRound /> Change password
              </Link>
            </Button>
          </CardContent>
        </Card>
      </div>
    </>
  );
}
