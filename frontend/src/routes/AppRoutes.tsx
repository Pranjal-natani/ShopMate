import { lazy, Suspense, type ReactNode } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import { PageLoader } from '@/components/feedback/States';
import { HOME_BY_ROLE, useAuth } from '@/contexts/auth-context';
import { ProtectedRoute } from '@/routes/ProtectedRoute';
import { RoleRoute } from '@/routes/RoleRoute';

// Pages load on demand so each role only downloads what it uses.
const LoginPage = lazy(() => import('@/pages/auth/LoginPage'));
const ChangePasswordPage = lazy(() => import('@/pages/auth/ChangePasswordPage'));
const NotFoundPage = lazy(() => import('@/pages/errors/NotFoundPage'));
const AccountPage = lazy(() => import('@/pages/common/AccountPage'));

const AdminLayout = lazy(() => import('@/layouts/AdminLayout'));
const ShopkeeperLayout = lazy(() => import('@/layouts/ShopkeeperLayout'));
const StaffLayout = lazy(() => import('@/layouts/StaffLayout'));
const CustomerLayout = lazy(() => import('@/layouts/CustomerLayout'));

const AdminDashboardPage = lazy(() => import('@/features/shop/AdminDashboardPage'));
const AdminShopPage = lazy(() => import('@/features/shop/AdminShopPage'));
const AdminShopkeeperPage = lazy(() => import('@/features/shop/AdminShopkeeperPage'));

const ShopkeeperDashboardPage = lazy(() => import('@/features/dashboard/ShopkeeperDashboardPage'));
const StaffDashboardPage = lazy(() => import('@/features/dashboard/StaffDashboardPage'));
const CustomersPage = lazy(() => import('@/features/customers/CustomersPage'));
const CustomerDetailPage = lazy(() => import('@/features/customers/CustomerDetailPage'));
const StaffCustomerPage = lazy(() => import('@/features/customers/StaffCustomerPage'));
const ProductsPage = lazy(() => import('@/features/products/ProductsPage'));
const StaffPage = lazy(() => import('@/features/staff/StaffPage'));
const NewSalePage = lazy(() => import('@/features/sales/NewSalePage'));
const SalesListPage = lazy(() => import('@/features/sales/SalesListPage'));
const SaleDetailPage = lazy(() => import('@/features/sales/SaleDetailPage'));
const CorrectSalePage = lazy(() => import('@/features/sales/CorrectSalePage'));
const RecordPaymentPage = lazy(() => import('@/features/payments/RecordPaymentPage'));
const PaymentsPage = lazy(() => import('@/features/payments/PaymentsPage'));
const PaymentDetailPage = lazy(() => import('@/features/payments/PaymentDetailPage'));
const DuesOverviewPage = lazy(() => import('@/features/ledger/DuesOverviewPage'));
const ReportsPage = lazy(() => import('@/features/reports/ReportsPage'));
const NotificationsPage = lazy(() => import('@/features/notifications/NotificationsPage'));

const CustomerDashboardPage = lazy(() => import('@/features/ledger/CustomerPortalPages').then((m) => ({ default: m.CustomerDashboardPage })));
const MyPurchasesPage = lazy(() => import('@/features/ledger/CustomerPortalPages').then((m) => ({ default: m.MyPurchasesPage })));
const MyPaymentsPage = lazy(() => import('@/features/ledger/CustomerPortalPages').then((m) => ({ default: m.MyPaymentsPage })));
const MyDuesPage = lazy(() => import('@/features/ledger/CustomerPortalPages').then((m) => ({ default: m.MyDuesPage })));
const MyStatementPage = lazy(() => import('@/features/ledger/CustomerPortalPages').then((m) => ({ default: m.MyStatementPage })));
const MyProfilePage = lazy(() => import('@/features/ledger/CustomerPortalPages').then((m) => ({ default: m.MyProfilePage })));

function Page({ children }: { children: ReactNode }) {
  return <Suspense fallback={<PageLoader />}>{children}</Suspense>;
}

function HomeRedirect() {
  const { status, role, mustChangePassword } = useAuth();
  if (status === 'loading') return <PageLoader />;
  if (status === 'anonymous' || !role) return <Navigate to="/login" replace />;
  return <Navigate to={mustChangePassword ? '/change-password' : HOME_BY_ROLE[role]} replace />;
}

export function AppRoutes() {
  return (
    <Page>
      <Routes>
        <Route path="/" element={<HomeRedirect />} />
        <Route path="/login" element={<LoginPage />} />

        <Route element={<ProtectedRoute />}>
          <Route path="/change-password" element={<ChangePasswordPage />} />

          <Route element={<RoleRoute roles={['ADMIN']} />}>
            <Route path="/admin" element={<AdminLayout />}>
              <Route index element={<Page><AdminDashboardPage /></Page>} />
              <Route path="shop" element={<Page><AdminShopPage /></Page>} />
              <Route path="shopkeeper" element={<Page><AdminShopkeeperPage /></Page>} />
              <Route path="account" element={<Page><AccountPage /></Page>} />
              <Route path="*" element={<Page><NotFoundPage /></Page>} />
            </Route>
          </Route>

          <Route element={<RoleRoute roles={['SHOPKEEPER']} />}>
            <Route path="/shop" element={<ShopkeeperLayout />}>
              <Route index element={<Page><ShopkeeperDashboardPage /></Page>} />
              <Route path="customers" element={<Page><CustomersPage basePath="/shop" canManage /></Page>} />
              <Route path="customers/:customerId" element={<Page><CustomerDetailPage /></Page>} />
              <Route path="products" element={<Page><ProductsPage basePath="/shop" canManage /></Page>} />
              <Route path="staff" element={<Page><StaffPage /></Page>} />
              <Route path="sales" element={<Page><SalesListPage basePath="/shop" customerBase="/shop/customers" /></Page>} />
              <Route path="sales/new" element={<Page><NewSalePage basePath="/shop" /></Page>} />
              <Route path="sales/:saleId" element={<Page><SaleDetailPage basePath="/shop" listPath="/shop/sales" customerBase="/shop/customers" canCorrect /></Page>} />
              <Route path="sales/:saleId/correct" element={<Page><CorrectSalePage basePath="/shop" /></Page>} />
              <Route path="payments" element={<Page><PaymentsPage /></Page>} />
              <Route path="payments/new" element={<Page><RecordPaymentPage /></Page>} />
              <Route path="payments/:customerId/:paymentId" element={<Page><PaymentDetailPage /></Page>} />
              <Route path="dues" element={<Page><DuesOverviewPage /></Page>} />
              <Route path="reports" element={<Page><ReportsPage /></Page>} />
              <Route path="account" element={<Page><AccountPage /></Page>} />
              <Route path="*" element={<Page><NotFoundPage /></Page>} />
            </Route>
          </Route>

          <Route element={<RoleRoute roles={['STAFF']} />}>
            <Route path="/staff" element={<StaffLayout />}>
              <Route index element={<Page><StaffDashboardPage /></Page>} />
              <Route path="customers" element={<Page><CustomersPage basePath="/staff" canManage={false} /></Page>} />
              <Route path="customers/:customerId" element={<Page><StaffCustomerPage /></Page>} />
              <Route path="products" element={<Page><ProductsPage basePath="/staff" canManage={false} /></Page>} />
              <Route path="sales" element={<Page><SalesListPage basePath="/staff" customerBase="/staff/customers" /></Page>} />
              <Route path="sales/new" element={<Page><NewSalePage basePath="/staff" /></Page>} />
              <Route path="sales/:saleId" element={<Page><SaleDetailPage basePath="/staff" listPath="/staff/sales" customerBase="/staff/customers" /></Page>} />
              <Route path="account" element={<Page><AccountPage /></Page>} />
              <Route path="*" element={<Page><NotFoundPage /></Page>} />
            </Route>
          </Route>

          <Route element={<RoleRoute roles={['CUSTOMER']} />}>
            <Route path="/me" element={<CustomerLayout />}>
              <Route index element={<Page><CustomerDashboardPage /></Page>} />
              <Route path="purchases" element={<Page><MyPurchasesPage /></Page>} />
              <Route path="purchases/:saleId" element={<Page><SaleDetailPage basePath="/me" listPath="/me/purchases" listLabel="My purchases" allowNewSale={false} /></Page>} />
              <Route path="payments" element={<Page><MyPaymentsPage /></Page>} />
              <Route path="dues" element={<Page><MyDuesPage /></Page>} />
              <Route path="statement" element={<Page><MyStatementPage /></Page>} />
              <Route path="notifications" element={<Page><NotificationsPage /></Page>} />
              <Route path="profile" element={<Page><MyProfilePage /></Page>} />
              <Route path="*" element={<Page><NotFoundPage /></Page>} />
            </Route>
          </Route>
        </Route>

        <Route path="*" element={<NotFoundPage />} />
      </Routes>
    </Page>
  );
}
