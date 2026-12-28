# ShopMate Frontend

React client for all four ShopMate roles. It uses the existing backend as the source of truth: every figure on
screen (balances, totals, available credit, allocations, report sums) comes from the API. The API contract is in
[`FRONTEND-API.md`](FRONTEND-API.md); how to run it is in the main [README](../README.md#frontend).

## Stack

| Concern | Library |
|---|---|
| UI | React 19, TypeScript 6 (strict), Vite 8 |
| Styling | Tailwind CSS 4 with design tokens in `src/index.css` |
| Components | shadcn/ui pattern: Radix primitives (`radix-ui`) + `class-variance-authority` + `tailwind-merge`, in `src/components/ui` (`components.json` lets the shadcn CLI add more) |
| Routing | React Router 7 (`BrowserRouter`), pages lazy-loaded per route |
| Server state | TanStack Query 5 (caching, invalidation after mutations) |
| HTTP | Axios, one client in `src/services/apiClient.ts` |
| Forms | React Hook Form + Zod 4 |
| Charts | Recharts 3 (only loaded by the Shopkeeper dashboard) |
| Icons, dates, toasts | Lucide, date-fns, Sonner |
| Tests | Vitest (pure logic) |

No Redux: authentication is a React context, everything else is server state in TanStack Query.

## Structure

```text
frontend/
├── public/                 favicon.svg, logo.svg
├── src/
│   ├── components/
│   │   ├── ui/             Button, Input/NativeSelect/Textarea, Label, Card, Badge, Dialog/Sheet, AlertDialog,
│   │   │                   DropdownMenu, Table, Tabs, Skeleton, Toaster
│   │   ├── common/         PageHeader (title + breadcrumbs), KpiCard, StatusBadges, ConfirmDialog, Pagination,
│   │   │                   SearchInput, DateRangeFilter, DetailList, LinkButton, Logo
│   │   ├── forms/          FormField, PasswordInput, MoneyInput, AccountForm, ResetPasswordDialog
│   │   ├── tables/         DataTable (loading, error + retry, empty states, keyboard-accessible row links)
│   │   ├── charts/         MoneyBarChart, MoneyDonutChart, palette
│   │   └── feedback/       EmptyState, ErrorState, skeletons, PageLoader, InlineAlert
│   ├── features/
│   │   ├── shop/           Admin: dashboard, shop setup, Shopkeeper account
│   │   ├── dashboard/      Shopkeeper and Staff dashboards
│   │   ├── customers/      list, Shopkeeper detail (tabs), Staff view, picker, dialogs, credit summary
│   │   ├── products/       list, add/edit dialog, deactivate
│   │   ├── staff/          Staff accounts
│   │   ├── sales/          new sale (cart), list, detail
│   │   ├── payments/       record (confirm + receipt), list, detail
│   │   ├── ledger/         purchases, payments, dues, statement, dues overview, customer portal pages
│   │   ├── credit-limits/  credit-limit history table
│   │   ├── notifications/  customer notifications
│   │   └── reports/        reports with PDF/Excel export
│   ├── layouts/            AppShell (sidebar, drawer, top bar, user menu, bell) + one layout per role, AuthLayout
│   ├── pages/              auth (login, change password), errors (403, 404), common (account)
│   ├── routes/             AppRoutes, ProtectedRoute, RoleRoute
│   ├── services/           apiClient, session, one service per API area
│   ├── contexts/           AuthContext
│   ├── hooks/              query keys, useShop/useShopToday, useDebouncedValue
│   ├── schemas/            Zod schemas for every form
│   ├── types/              API request/response types (match the backend contracts)
│   ├── utils/              exact decimal maths, formatting, dates, errors, idempotency, downloads
│   └── config/             environment configuration
├── .env.example
└── vite.config.ts          dev/preview proxy for /api and /health
```

## Authentication

- `POST /api/auth/login`, then `GET /api/auth/me` for the account. The token, expiry, role and the
  `mustChangePassword` flag are kept in `sessionStorage` (survives a reload, not closing the tab); the token is never
  logged. A timer ends the session at `expiresAt`; there is no refresh token.
- The Axios client adds `Authorization: Bearer …`. Any **401** (except a failed login) ends the session and shows
  "Your session has ended" on the sign-in page. A **403 `PASSWORD_CHANGE_REQUIRED`** anywhere switches the app to the
  password page.
- **Expiry warning:** during the last 5 minutes of a session a banner counts down and offers "Log in again now".
  When the session expires, the sign-in page says so, and after signing in again the user returns to the page they
  were on (same role only).
- **Other tabs:** signing out or changing the password revokes all of the user's tokens on the server. The tab
  that did it tells the other tabs signed in as the same user (`BroadcastChannel`), and they return to sign-in at
  once with "You were signed out in another tab". Tabs signed in as other users are not affected.
- First customer sign-in: `mustChangePassword: true` sends the customer to `/change-password`; every other route
  redirects there and no portal navigation is shown. After `POST /api/auth/change-password` (which revokes all
  tokens) the app signs in again with the new password and opens the portal. The page navigates only after the
  server confirmed the change; a failed attempt keeps the user on the page with the error.
- Routes are protected by role (`RoleRoute`); another role's URL shows the 403 page. Navigation only lists the
  role's own pages. The backend still authorizes every request.

## Screens

| Role | Screens |
|---|---|
| Admin | Dashboard with setup progress; shop setup (once); Shopkeeper account: create (once), view, suspend/restore, reset password |
| Shopkeeper | Dashboard (KPIs, sales per day, collections by method, top outstanding, overdue vs not due, recent sales/payments, overdue customers); customers (search, paging, register with login, detail with statement, purchases, payments, due dates, credit-limit history, profile; edit, change limit, block/unblock/inactive, reset password); products (add, edit, deactivate); staff (create, view, block/restore, reset password); new credit sale; sales list and detail; record payment with confirmation and receipt; payments list and detail; dues overview; reports with PDF/Excel export |
| Staff | Dashboard (credit check, today's sales); customers (search, credit availability, their sales); products (read only); new credit sale; sales list and detail |
| Customer | Overview (limit, outstanding, available, due soon, overdue, upcoming dues, recent purchases and payments); purchases with item snapshots; purchase detail; payments with allocations; dues; account statement; notifications (read, mark all read, bell with unread count); profile |
| All | Log in, change password, my account, 403, 404 |

## Rules the UI follows

- **No duplicated business logic.** The sale screen shows an *estimated* total computed with the backend's
  rounding (exact BigInt maths, half away from zero) and flags totals above the available credit; the server
  decides. Payment allocation (FIFO), balances, due status and report totals are only displayed.
- **Idempotency.** Sales and payments send an `Idempotency-Key` (`IdempotencyKeyManager`). A retry of the same
  request reuses the key; after a failure that saved nothing (4xx) a changed request gets a new key. Buttons are
  disabled while a request runs. A replayed response is reported as "already recorded".
- **Uncertain outcomes.** When no response arrives (network error, timeout) or the server fails (5xx), the sale or
  payment may have been recorded. The key is then *pinned*: "Retry safely" sends the same request with the same
  key (the server returns the recorded one), and a changed request is also sent with that key, so the server
  refuses it with 409 instead of recording a second transaction. The page shows a warning with a link to check
  the recorded sales or payments, and the user starts a new operation only by confirming it ("It was not recorded,
  start over" / "Start a new sale").
- **Current prices.** Just before recording a sale the app reloads the active products. If a price, unit or name
  changed, or a product was deactivated, the cart is updated, the user is told, and nothing is sent until they
  confirm the new total. A sale holds at most 100 products; further "Add" buttons are disabled with an explanation.
- **Customer links.** A sale or payment page opened with `?customerId=` for a customer that does not exist or
  cannot be loaded shows the error and lets the user choose another customer.
- **Validation** mirrors the documented API rules: money ≤ 2 decimals; quantities > 0, ≤ 3 decimals, ≤ 1,000,000,
  whole numbers for pieces and packets; phone 10–15 digits; password policy; payment date not in the future (shop
  time zone). Server messages are shown next to the matching field (for example a duplicate email).
- **Dates.** Business dates (`yyyy-MM-dd`) are displayed as-is, without time-zone conversion; "today" uses the
  shop time zone from `GET /api/shop`. Timestamps are UTC and shown in local time.
- **Sensitive actions** (blocking, deactivating, suspending, recording a payment) use confirmation dialogs.
  Passwords are never shown after an account is created or reset.

## API usage notes

- The payments list uses the payment report (`GET /api/reports/details`) because the API has no payment-list
  endpoint; payment details come from the customer's ledger.
- Sales lists carry only `customerId`. Names come from one cached customer directory built from
  `GET /api/customers?pageSize=100` (up to 10 pages, refreshed every 5 minutes and after customer changes); only ids
  missing from it fall back to `GET /api/customers/{id}`.
- The sales list filters by customer (picker or `?customerId=`) and by date range, or shows all dates
  (`?range=all`, latest 200). Customer pages link to their filtered sales list.
- Paged lists correct an out-of-range `?page=` (for example an old link) to the last existing page.
- Report downloads are fetched with the Bearer header and saved under the file name from `Content-Disposition`.

## Accessibility

- Table rows can be clicked with the mouse; keyboard and screen-reader users get one real link or button per row
  ("Open sale 12"), which becomes visible when focused. Rows are not focusable themselves, so no interactive
  elements are nested.
- The customer picker is a list of buttons named "Select {name}, {phone}"; form fields have labels, field errors
  are announced (`role="alert"`), and pagination is a labelled `nav`.

## Security headers (production)

`vite preview` serves the build with the headers a production web server should send (`SECURITY_HEADERS` in
`vite.config.ts`). The end-to-end tests run against them and fail on any Content-Security-Policy violation.

```text
Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline';
  img-src 'self' data: blob:; font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self';
  form-action 'self'; frame-ancestors 'none'
X-Content-Type-Options: nosniff
X-Frame-Options: DENY
Referrer-Policy: strict-origin-when-cross-origin
Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=()
Cross-Origin-Opener-Policy: same-origin
```

- `style-src 'unsafe-inline'` is needed because Radix and Recharts set inline element styles; scripts are limited
  to the app's own files, so injected scripts cannot run.
- The token lives in `sessionStorage`, which scripts on the page can read; the CSP above is the main protection.
  Moving the token to an `httpOnly` cookie would need backend changes.
- Serve the site over HTTPS only and add `Strict-Transport-Security` at the web server (the API already sends it
  outside Development). The dev server (`npm run dev`) does not send these headers because hot reload needs inline
  scripts.

## Verification (21 Dec 2026)

| Check | Result |
|---|---|
| `npm run typecheck` | 0 errors |
| `npm run lint` | 0 errors, 0 warnings |
| `npm test` | 41 tests in 5 files passed |
| `npm run build` | succeeded, no warnings |
| Browser end-to-end (Edge, Playwright, production build via `vite preview` with the security headers, real backend on `ShopMateDb_Dev`) | 214 checks passed, 0 failed; no console errors or CSP violations |

The end-to-end run covered:

- **Workflows:** Admin setup (validation, shop, Shopkeeper create/suspend/restore/reset); products (KG, LITRE,
  PIECE, GRAM; edit; deactivate); staff; customer registration (duplicate email); search by name and phone;
  credit-limit change and history; Staff sales with 1.5 kg, 2.5 L and 250 g (whole-number rule, over-limit
  warning, due date exactly 7 days after the sale date); a ₹400 UPI payment allocated FIFO (₹352.25, then ₹47.75);
  sale statuses; ledger tabs; payment list and detail; block/unblock; dashboard figures and charts; PDF and Excel
  downloads; customer first-login password change; portal pages and notifications.
- **Roles:** Staff and Customer get the 403 page on other roles' routes; a customer opening another customer's sale
  gets 404; Staff pages show no management actions.
- **Review fixes:** voluntary password change with two failed attempts (stays on the page) then success; unknown
  `?customerId=` on the sale and payment pages; `?page=99`; failed mark-as-read with retry; no status column on
  products; sales filter by customer and all dates, plus "View all sales" links; keyboard opening of table rows and
  no focusable rows; one directory request and no per-customer requests on the sales list; session warning,
  dismiss, countdown, expiry message and return to the same page; invalid token; sign-out ending a second tab at
  once; price change and product deactivation detected before recording; a lost sale response retried safely
  (replayed, not duplicated); a changed sale after a lost response refused by the server (409); a lost payment
  response retried safely; the 100-product limit.
- **Responsive:** every Admin, Shopkeeper, Staff and Customer page at 390 px and 820 px: collapsed sidebar,
  working drawer, no horizontal page overflow, all controls on screen (tables scroll inside their cards), and one
  dialog per role fitting the screen.
- **Database:** exactly 6 sales and 2 payments after the uncertain-outcome tests (no duplicates); one linked
  Shopkeeper; every customer has a login; balances and allocations reconcile; no passwords in the audit log. All
  test rows were deleted afterwards (row counts identical to before) and `ShopMateDb` was unchanged.

## Known limitations

- No CORS: the frontend must be served from the same origin as the API (Vite proxy in development, reverse proxy in
  production).
- Sessions last 60 minutes (no refresh token); the user signs in again.
- Notifications are polled every 60 seconds (the API has no push channel) and exist for customers only.
- Shopkeeper dashboard counts that the API does not expose (active customers, total credit limit across all
  customers) are not shown rather than computed in the browser.
- Deactivated products are not listed (the API lists active products only) and cannot be reactivated.
- Upcoming (not yet overdue) dues are shown per customer; the shop-wide dues page lists overdue sales and
  outstanding balances, which is what the report API provides.
- The payments list and the dashboard load the full report for the selected period (there is no payment-list or
  dashboard-summary endpoint); fine for a single shop, heavier for long periods with many transactions.
- Sales lists show at most the latest 200 sales per query (API limit); narrow the dates to see older ones.
- The customer-name directory loads at most 1,000 customers; names beyond that are fetched one by one.
- The shop-not-initialized state (409 on business APIs) has a dedicated message but is reachable only for accounts
  created outside the setup sequence, so it is covered by unit tests rather than the browser run.
- The backend logs a client that disconnects during a database query (for example a fast page change) as an error
  ("A severe error occurred on the current command"). No response reaches the browser, so users are not affected;
  this is backend logging behaviour and was left unchanged.


## Display conventions

- **Reference numbers** are presentation only, derived from database ids in src/utils/reference.ts: SALE-0001, PAY-0001, CUST-0001. They carry no year, because payment allocations have no date and ids are global.
- **Notification text** from the backend (ids, plain amounts, ISO dates) is rewritten for display by riendlyNotificationMessage (CUST/SALE references, ₹ amounts, dd MMM yyyy). Stored text is unchanged.
- **Logout:** a normal log out shows 'You have been logged out successfully.'. Each tab ignores its own cross-tab broadcast (TAB_ID in uthChannel.ts), so only other tabs show the 'logged out in another tab' message.
- **Dev accounts:** the credentials file lives outside the repo (%USERPROFILE%\ShopMate-dev-credentials.txt). Passwords must satisfy the backend policy (upper-case letter required).
