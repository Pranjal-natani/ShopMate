import {
  BadgeIndianRupee,
  Bell,
  BookOpenText,
  CalendarClock,
  FileBarChart2,
  LayoutDashboard,
  Package,
  ReceiptText,
  ShoppingCart,
  Store,
  UserCircle,
  UserCog,
  Users,
  Wallet,
  type LucideIcon,
} from 'lucide-react';

export interface NavItem {
  label: string;
  to: string;
  icon: LucideIcon;
  /** Match only the exact path (dashboards). */
  end?: boolean;
}

export interface NavSection {
  title?: string;
  items: NavItem[];
}

export const ADMIN_NAV: NavSection[] = [
  {
    items: [
      { label: 'Dashboard', to: '/admin', icon: LayoutDashboard, end: true },
      { label: 'Shop profile', to: '/admin/shop', icon: Store },
      { label: 'Shopkeeper', to: '/admin/shopkeeper', icon: UserCog },
    ],
  },
];

export const SHOPKEEPER_NAV: NavSection[] = [
  { items: [{ label: 'Dashboard', to: '/shop', icon: LayoutDashboard, end: true }] },
  {
    title: 'Sales and payments',
    items: [
      { label: 'New sale', to: '/shop/sales/new', icon: ShoppingCart },
      { label: 'Sales', to: '/shop/sales', icon: ReceiptText },
      { label: 'Record payment', to: '/shop/payments/new', icon: BadgeIndianRupee },
      { label: 'Payments', to: '/shop/payments', icon: Wallet },
      { label: 'Dues', to: '/shop/dues', icon: CalendarClock },
    ],
  },
  {
    title: 'Shop',
    items: [
      { label: 'Customers', to: '/shop/customers', icon: Users },
      { label: 'Products', to: '/shop/products', icon: Package },
      { label: 'Staff', to: '/shop/staff', icon: UserCog },
      { label: 'Reports', to: '/shop/reports', icon: FileBarChart2 },
    ],
  },
];

export const STAFF_NAV: NavSection[] = [
  { items: [{ label: 'Dashboard', to: '/staff', icon: LayoutDashboard, end: true }] },
  {
    items: [
      { label: 'New sale', to: '/staff/sales/new', icon: ShoppingCart },
      { label: 'Sales', to: '/staff/sales', icon: ReceiptText },
      { label: 'Customers', to: '/staff/customers', icon: Users },
      { label: 'Products', to: '/staff/products', icon: Package },
    ],
  },
];

export const CUSTOMER_NAV: NavSection[] = [
  {
    items: [
      { label: 'Dashboard', to: '/me', icon: LayoutDashboard, end: true },
      { label: 'My purchases', to: '/me/purchases', icon: ShoppingCart },
      { label: 'My payments', to: '/me/payments', icon: Wallet },
      { label: 'My dues', to: '/me/dues', icon: CalendarClock },
      { label: 'Statement', to: '/me/statement', icon: BookOpenText },
      { label: 'Notifications', to: '/me/notifications', icon: Bell },
      { label: 'My profile', to: '/me/profile', icon: UserCircle },
    ],
  },
];
