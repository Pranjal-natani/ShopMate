# ShopMate – Smart Shop Credit & Recovery Management System

ShopMate is a single-shop system for managing customers, credit limits, products, itemized credit sales,
payments (FIFO allocation), outstanding balances, due dates and customer account history: an ASP.NET Core Web API
backend and a React frontend.

Roles: Admin, Shopkeeper, Staff, Customer.

> **Status: Level 1 and Level 2 implemented, backend and frontend.** Authentication, account management, customers,
> products, credit sales, FIFO payments, customer ledger and dues, in-app notifications with a background due-date
> service, reports, Admin shop initialization and idempotent sales and payments (Level 1), plus credit-limit history
> and PDF/Excel report export (Level 2). The React frontend (`frontend/`) covers all four roles; see
> [Frontend](#frontend) and [`docs/FRONTEND.md`](docs/FRONTEND.md). API reference for clients:
> [`docs/FRONTEND-API.md`](docs/FRONTEND-API.md).

## Implemented

| Area | What exists | Where |
|---|---|---|
| Solution | Three-project layered solution plus a test project, SDK pinned to .NET 10 | `ShopMate.sln`, `global.json` |
| Database schema | Entities, EF Core configurations (constraints, indexes, `NO ACTION` deletes) and the `InitialCreate` migration | `ShopMate.Business/Entities`, `ShopMate.Data/Database/Configurations`, `ShopMate.Data/Migrations` |
| Authentication | ASP.NET Core Identity (integer keys, hashed passwords, lockout) and JWT bearer tokens (HS256) | `ShopMate.Data/Identity`, `ShopMate.Data/Security`, `ShopMate.Server/Extensions/AuthenticationExtensions.cs` |
| Authorization | Every endpoint requires a valid token unless marked `[AllowAnonymous]`; role checks with `[Authorize(Roles = ...)]` | `ShopMate.Server/Controllers` |
| Setup | Admin initializes the shop, then creates the one initial Shopkeeper; every other API returns 409 until the shop is initialized | `ShopMate.Business/Shops/ShopService.cs`, `ShopMate.Server/Filters/RequireInitializedShopFilter.cs`, `AdminController` |
| Accounts | Admin created at startup from configuration; Admin manages the Shopkeeper login only; Shopkeeper creates and manages Staff and resets customer logins; anyone changes their own password; audited | `ShopMate.Business/Auth/AccountManagementService.cs`, `ShopMate.Data/Identity`, `AdminController`, `ShopController`, `AuthController` |
| Customers | Register with login (one transaction), update, search, credit limit, block/unblock/deactivate, reset login password; audited | `ShopMate.Business/Customers/CustomerService.cs`, `CustomersController` |
| Products | Add, update (name, unit, price), deactivate, list active; units KG/GRAM/LITRE/PIECE/PACKET; audited | `ShopMate.Business/Products/ProductService.cs`, `ProductsController` |
| Credit sales | Multi-item sales with DB prices, item snapshots, backend totals, credit-limit check, fixed 7-day due date | `ShopMate.Business/Sales/CreditSaleService.cs`, `SalesController` |
| Payments | Verified Cash/UPI payments, FIFO allocation (SaleDate, then sale id), sale status updates | `ShopMate.Business/Payments/PaymentService.cs`, `PaymentsController` |
| Ledger and dues | Purchases with items and allocations, payments with allocations, balances, due and overdue state | `ShopMate.Business/Ledger/LedgerService.cs`, `CustomersController` |
| Notifications | Sale, payment, due-soon and overdue notifications; read/unread; hourly background check | `ShopMate.Business/Notifications`, `ShopMate.Server/Background/DueDateReminderWorker.cs`, `NotificationsController` |
| Reports | Sales, payments (Cash/UPI), outstanding and overdue summary and detail reports for a date range | `ShopMate.Business/Reports/ReportService.cs`, `ShopMate.Data/Repositories/ReportQueries.cs`, `ReportsController` |
| Credit-limit history (Level 2) | Every credit-limit assignment and change, with previous/new value, acting user and UTC time; paged API | `ShopMate.Business/Customers/CustomerService.cs`, `ShopMate.Data/Repositories/CreditLimitHistoryRepository.cs`, `CustomersController` |
| Report export (Level 2) | PDF (QuestPDF) and Excel (ClosedXML) files for all reports, built from one shared layout | `ShopMate.Data/Reports`, `ReportsController` |
| Shop calendar | Business dates use the configured shop time zone (`Shop:TimeZoneId`, default `Asia/Kolkata`) | `ShopMate.Business/Time/ShopClock.cs` |
| Persistence | Repositories and unit of work over EF Core; concurrency (row version, deadlock) → 409, unique-index violations → 400 | `ShopMate.Business/Persistence`, `ShopMate.Data/Repositories`, `ShopMate.Data/Database/UnitOfWork.cs` |
| Audit | Accounts, customers, products, credit sales and payments recorded in `AuditLogs` in the same transaction | `ShopMate.Data/Repositories/AuditTrail.cs` |
| API documentation | Swagger UI and OpenAPI JSON with a Bearer "Authorize" button, **Development only** | `ShopMate.Server/Extensions/SwaggerExtensions.cs` |
| Error handling | `BusinessException` → 400, not found → 404, conflicts → 409, malformed or oversized requests keep their 4xx status, unexpected exceptions → 500 (no details outside Development); all as ProblemDetails (`application/problem+json`, with `traceId`) | `ShopMate.Server/Middleware/ExceptionHandlingMiddleware.cs`, `Program.cs` |
| Health check | `GET /health` (anonymous) returns `Healthy` (200) or `Unhealthy` (503) | `ShopMate.Data/DependencyInjection.cs`, `Program.cs` |
| Tests | xUnit unit tests, in-memory API integration tests, and opt-in SQL Server tests on a temporary `ShopMateDb_Test` database | `tests/ShopMate.Tests` |

### API endpoints

| Method and path | Access | Purpose |
|---|---|---|
| `POST /api/auth/login` | Anonymous | Returns `accessToken`, `tokenType`, `expiresAt`, `role`, `mustChangePassword` |
| `POST /api/auth/logout` | Any authenticated user | Revokes all of the user's tokens (security stamp rotation) |
| `GET /api/auth/me` | Any authenticated user | Current account including `mustChangePassword` (no password hash or other Identity internals) |
| `POST /api/auth/change-password` | Any authenticated user | Change own password (`currentPassword`, `newPassword`); revokes all of the user's tokens |
| `POST /api/admin/shop` | Admin | Initialize the single shop (`name`, optional `address`, `phone`); once only (409 afterwards) |
| `GET /api/shop` | Any authenticated user | Shop details and the configured time zone (404 before initialization) |
| `POST /api/admin/shopkeeper` | Admin | Create the initial Shopkeeper (`fullName`, `email`, `password`); only after initialization, once (409 before initialization and afterwards) |
| `GET /api/admin/shopkeeper` | Admin | The Shopkeeper account (404 before it is created) |
| `POST /api/admin/shopkeeper/deactivate`, `.../activate` | Admin | Suspend or restore the Shopkeeper's login |
| `POST /api/admin/shopkeeper/reset-password` | Admin | Set a new password (`newPassword`) for the Shopkeeper |
| `POST /api/shop/staff` | Shopkeeper | Create a Staff account |
| `GET /api/shop/staff?isActive=&search=` | Shopkeeper | Staff accounts (max 200) |
| `GET /api/shop/staff/{id}` | Shopkeeper | One Staff account |
| `POST /api/shop/staff/{id}/deactivate`, `.../activate` | Shopkeeper | Block or restore login for a Staff account |
| `POST /api/shop/staff/{id}/reset-password` | Shopkeeper | Set a new password (`newPassword`) for a Staff account |
| `POST /api/customers` | Shopkeeper | Register a customer and their login (`name`, `phone`, `creditLimit`, `email`, `password`) |
| `GET /api/customers?search=&page=&pageSize=` | Shopkeeper, Staff | Search by name or phone, ordered by name then id; paged (`pageSize` 1–100, default 50) |
| `GET /api/customers/{id}` | Shopkeeper, Staff, Customer (own record only) | Credit limit, outstanding, available credit, status |
| `PUT /api/customers/{id}` | Shopkeeper | Update name and phone |
| `PATCH /api/customers/{id}/credit-limit` | Shopkeeper | Assign a new credit limit (may be below the outstanding balance); recorded in the credit-limit history |
| `GET /api/customers/{id}/credit-limit-history?page=&pageSize=` | Shopkeeper | Credit-limit history, newest first (page ≥ 1, default 1; pageSize 1–100, default 20) |
| `PATCH /api/customers/{id}/status` | Shopkeeper | `ACTIVE` (unblock), `BLOCKED`, `INACTIVE` |
| `POST /api/customers/{id}/reset-password` | Shopkeeper | Set a new login password (`newPassword`) for the customer (204) |
| `POST /api/products` | Shopkeeper | Add a product (`name`, `sellingPrice`, `unit`, default `PIECE`) |
| `GET /api/products?search=` | Shopkeeper, Staff | Active products only |
| `GET /api/products/{id}` | Shopkeeper, Staff | One product, including deactivated ones |
| `PUT /api/products/{id}` | Shopkeeper | Update name, unit and price |
| `POST /api/products/{id}/deactivate` | Shopkeeper | Remove from new sales (history is kept) |
| `POST /api/sales` | Shopkeeper, Staff | Record a credit sale (`customerId`, `items[{productId, quantity}]`); **`Idempotency-Key` header required** |
| `GET /api/sales/{id}` | Shopkeeper, Staff, Customer (own sales only) | Items, amounts, due state, payment allocations |
| `GET /api/sales?customerId=&from=&to=` | Shopkeeper, Staff | Recorded sales, newest first (max 200) |
| `POST /api/payments` | Shopkeeper | Record a verified payment (`customerId`, `amount`, `method`, optional `paymentDate`); **`Idempotency-Key` header required** |
| `GET /api/customers/me` | Customer | Own customer record (gives the `customerId` for the ledger) |
| `GET /api/customers/{id}/ledger` | Shopkeeper, Customer (own) | Credit position, purchases, payments, FIFO allocations |
| `GET /api/customers/{id}/dues` | Shopkeeper, Customer (own) | Sale-wise due dates: `PAID`, `UPCOMING`, `DUE_SOON`, `OVERDUE` |
| `GET /api/notifications?unreadOnly=` | Customer | Own notifications, newest first (max 100) |
| `POST /api/notifications/{id}/read` | Customer | Mark one as read |
| `POST /api/notifications/read-all` | Customer | Mark all as read |
| `GET /api/reports/summary?from=&to=` | Shopkeeper | Sales, payments, outstanding and overdue summary |
| `GET /api/reports/details?from=&to=` | Shopkeeper | Summary plus the four detail reports and their totals (exactly the exported data) |
| `GET /api/reports/export?format=&report=&from=&to=` | Shopkeeper | Download a report: `format` = `pdf` or `xlsx` (required); `report` = `all` (default), `sales`, `payments`, `outstanding`, `overdue` |

All APIs except login, the caller's own account (`/api/auth/*`), the Admin setup APIs (`/api/admin/*`) and
`GET /api/shop` return **409** until the Admin has initialized the shop (authorization is checked first, so 401/403
still come before 409).

There is no public registration, and no API can create an Admin account. Enum values are sent and returned as
upper-case strings (`ACTIVE`, `PACKET`, `PARTIALLY_PAID`); numeric values are rejected.

### Credit-limit history

- Viewing: Shopkeeper only (BRD: "The Shopkeeper can view the customer's credit-limit history"). Admin, Staff and
  Customer receive **403**; the BRD does not grant customers access to their own history. Unknown customer → **404**.
  Changing a limit stays Shopkeeper only (`PATCH /api/customers/{id}/credit-limit`).
- An entry stores `CustomerId`, `PreviousCreditLimit`, `NewCreditLimit`, `ChangedByUserId` and `ChangedAt` (UTC).
- Registration records the first assignment (`previousCreditLimit: null`). Customers registered before this
  feature have no first entry (none existed in `ShopMateDb_Dev`).
- Each successful change records one entry. Setting the current value again records nothing (no history, no
  audit entry, nothing saved); the database also rejects such an entry
  (`CK_CreditLimitHistory_Changed`: previous is NULL or differs from new).
- The customer update, the history entry and the `Customer.CreditLimitChanged` audit entry are saved in one
  transaction. If any part fails, nothing is saved. Concurrent changes to the same customer: one succeeds, the
  others get **409** (customer row version), so every committed change has exactly one entry.
- Existing rules are unchanged: limit ≥ 0, at most 2 decimals, and it may be set below the outstanding balance.
- Response: `customerId`, `page`, `pageSize`, `totalCount`, `totalPages` and `items[]` with `id`,
  `previousCreditLimit`, `newCreditLimit`, `changedByUserId`, `changedByName`, `changedAt`. Order: `changedAt`
  descending, then `id` descending. Invalid `page`/`pageSize` → **400**.
- Database: foreign keys to `Customers` and `AspNetUsers` with `NO ACTION` (history cannot be orphaned or
  deleted with its customer), index `(CustomerId, ChangedAt DESC, Id DESC)`.

### Customer and product rules (including documented defaults)

- Phone: 10 to 15 digits, optional leading `+`; spaces and dashes are removed. Several customers may share a phone.
- Money (credit limit, price): at most 2 decimal places (never rounded silently), at most 9,999,999,999.99.
  Credit limit ≥ 0; selling price > 0.
- Available credit = credit limit − outstanding; it may be negative after the limit is lowered.
- Customer status only controls new credit purchases. It does not affect the customer's login or history.
- Customer search returns `page`, `pageSize`, `totalCount`, `totalPages` and `items[]` (customer records). Without
  `search` it lists all customers page by page. Invalid `page`/`pageSize` → **400**.
- Product names are unique among active products (case-insensitive); a deactivated product's name can be reused.
  Deactivated products cannot be reactivated (not in the BRD).
- A sale share-locks the products it sells until it commits (`HOLDLOCK`). A deactivation or price change made at
  the same moment waits for that sale, so a sale is never saved with a product state that changed in between.
  Sales of the same product do not block each other.
- All timestamps (`createdAt`, `updatedAt`, `readAt`, `changedAt`, ...) are UTC and returned with a `Z` suffix.

### Credit sale and payment rules (including documented defaults)

- Only `ACTIVE` customers can buy. Only active products can be sold. Prices always come from the database;
  prices or totals sent by a client are ignored.
- Quantity: greater than 0, at most 3 decimal places, at most 1,000,000; whole numbers for `PIECE` and `PACKET`.
  Each product at most once per sale, 1 to 100 products per sale.
- Line total = round(quantity × unit price, 2), midpoint away from zero (same rule enforced by a SQL CHECK).
  A line whose total rounds to 0.00 is rejected. Sale total = sum of line totals.
- A sale is rejected when its total exceeds available credit (credit limit − outstanding).
- Sale date = today in the shop time zone; due date = sale date + 7 calendar days (stored, never editable).
- A sale is overdue when it is not fully paid and today is after its due date (paying on the due date is on time).
- Payments: greater than 0, at most 2 decimal places, at most the outstanding balance. Payment date defaults to
  today and cannot be in the future; any earlier date is accepted (it is the date the money was received and does
  not affect FIFO). Customers of any status can pay.
- FIFO: a payment is applied to the customer's oldest unpaid sales first (sale date, then sale id). Sales move
  `UNPAID` → `PARTIALLY_PAID` → `PAID`. The whole allocation is validated before any sale is changed.
- Each sale and payment is one database transaction (sale/payment, items/allocations, customer balance,
  notification, audit entry). Concurrent sales or payments for the same customer are serialized by the customer's
  row version: one succeeds and the other receives **409 Conflict** with nothing saved; the client should retry.
- Ledger and dues: Shopkeeper for any customer, a Customer for their own record. Staff see credit availability
  (`GET /api/customers/{id}`) and recorded sales. Staff cannot open the ledger, dues or payment list, and cannot
  record payments. A sale's detail (`GET /api/sales/{id}`) does show the payments allocated to that sale (payment
  id, date, method and amount), so Staff can see how much of a sale has been paid.

### Account management

| Caller | Can manage (list, view, deactivate, activate, reset password) |
|---|---|
| Admin | The initial Shopkeeper only: create once, view, deactivate, activate, reset password (`/api/admin/shopkeeper`; BRD 2.1 "create the initial Shopkeeper account, manage system-level access") |
| Shopkeeper | Staff logins (`/api/shop/staff`; BRD 2.2 "create and manage the Staff account") and customer login passwords (`POST /api/customers/{id}/reset-password`, part of customer management) |
| Staff, Customer | Nothing (403 on every account-management endpoint) |

- The Admin has no routine Staff or Customer account management (BRD 2.2 gives Staff to the Shopkeeper). The
  Admin keeps system-level access to the Shopkeeper login because nobody else can restore it (for example a
  forgotten password or a suspended Shopkeeper).
- Admin accounts are never listed or manageable through the API, so no one can deactivate or reset an Admin or
  themselves. Accounts outside the caller's scope (and unknown ids) return **404**.
- No operation changes a role; a `role` field sent in a request is ignored. There is no public registration.
- **Deactivate:** the account can no longer log in and every token already issued is rejected immediately (the
  Identity security stamp is rotated, so tokens stay invalid even after reactivation). Repeating it is a no-op.
- **Customer logins:** every customer gets a login at registration (`email` and an initial `password` set by the
  Shopkeeper in `POST /api/customers`). The customer account, the login, the first credit-limit history entry and
  the audit entries are saved in one transaction, so a rejected email or password leaves no customer record and a
  failure after the login was written leaves no login. Passwords are stored only as hashes and are never returned or
  logged. The database requires the login (`Customers.UserId` is `NOT NULL`, unique, foreign key to
  `AspNetUsers`), and a customer's login cannot be deleted while the customer exists. Customer status (`BLOCKED`, `INACTIVE`) only restricts purchases; the customer can
  still log in and read their history.
- **First customer login (forced password change):** a customer login created at registration, or after the
  Shopkeeper resets it with `POST /api/customers/{id}/reset-password`, is marked `MustChangePassword`. Login
  succeeds and returns `mustChangePassword: true` (also shown by `GET /api/auth/me`). Until the customer calls
  `POST /api/auth/change-password`, every API outside `/api/auth/*` returns **403** with ProblemDetails
  `code: "PASSWORD_CHANGE_REQUIRED"`. The flag is read from the database on every request (not stored in the
  token) and enforced by a global MVC filter (`RequirePasswordChangeFilter`). Changing the password clears the flag
  and revokes all tokens, so the customer logs in again. Staff, Shopkeeper and Admin logins are not forced to
  change their password after a reset.
- **Reset password:** the manager sets a new password that must meet the policy. The old password stops working,
  every token is revoked and any lockout is cleared. There is no e-mail based reset (no e-mail infrastructure in
  the BRD); the user can replace the password afterwards with `POST /api/auth/change-password`.
- **Change own password:** requires the current password; a wrong one counts as a failed login attempt (lockout
  after 5). All of the user's tokens are revoked, so the client must log in again (204).
- Concurrent changes to the same account return **409**. Audited as `User.Deactivated`, `User.Activated`,
  `User.PasswordReset` and `User.PasswordChanged` (with the acting user; never with a password).

### Setup sequence (BRD 4.1, scenarios 1 and 2)

1. The Admin initializes the shop: `POST /api/admin/shop`.
2. The Admin creates the initial Shopkeeper: `POST /api/admin/shopkeeper`.
3. The Shopkeeper logs in and runs the shop (Staff, customers, products, sales, payments, reports).

- Only the Admin can initialize the shop, exactly once. A repeated (or simultaneous second) request returns
  **409**. The database enforces the single shop as well (`CHECK SingletonKey = 1` plus a unique index).
- Name is required (max 100); address (max 250) and phone (same rule as customers) are optional. Audited as
  `Shop.Initialized`. The shop uses the configured `Shop:TimeZoneId`, returned by `GET /api/shop`.
- The initial Shopkeeper can only be created after initialization (**409** before) and only once (**409** after).
  The account is linked on the shop record (`Shops.ShopkeeperUserId`) in the same transaction. That column is an
  optimistic concurrency token, so of two simultaneous requests one commits and the other is rolled back,
  including the account it created. Audited as `User.Created` and `Shop.InitialShopkeeperCreated`.
- Until the shop is initialized every other API returns **409** ("The shop has not been initialized yet"), even for
  accounts written directly to the database. The check is a global MVC filter (`RequireInitializedShopFilter`);
  login, `/api/auth/*`, `/api/admin/*` and `GET /api/shop` are exempt.
- There is no public shop registration and no multi-shop support.

### Idempotent sales and payments

- Send `Idempotency-Key: <value>` (1–100 characters: letters, digits, `.`, `_`, `:`, `-`; for example a new UUID
  per intended sale or payment) with every `POST /api/sales` and `POST /api/payments`. The header is **mandatory**:
  a missing, empty or invalid key returns **400** and nothing is read or written. There is no code path that records a
  sale or payment without a key, and the database enforces it too (`NOT NULL` columns, CHECK constraint requiring a
  non-empty key and a 64-character fingerprint).
- The key is stored on the sale/payment together with a SHA-256 fingerprint of the normalized request (caller,
  customer, items or amount/method/date). Unique indexes (`UX_CreditSales_IdempotencyKey`,
  `UX_Payments_IdempotencyKey`) guarantee one record per key. Keys are compared exactly: the key columns use a
  binary collation (`Latin1_General_100_BIN2`), so `ABC` and `abc` are different keys.
- Same key, same request: **201** with the original sale/payment and header `Idempotent-Replayed: true`. Nothing new
  is recorded or allocated. The response is built from the stored sale/payment (ids, dates, items, amounts,
  allocations). Values that change over time are current, not as of the original request: the sale `status`, and
  the balances `customerOutstanding`, `customerAvailableCredit` and `outstandingAfterPayment`.
- Same key, different request (or a different user): **409**, nothing is recorded.
- Simultaneous duplicates: the key is saved in the same transaction as the sale/payment, so only one can commit;
  the others roll back completely and return the committed original.
- A request that fails validation stores nothing, so its key can be reused. Sale keys and payment keys are
  independent. Keys do not expire.

### Notifications and background processing

- `SALE_RECORDED` and `PAYMENT_RECORDED` are created with the sale or payment.
- A background service (`DueDateReminderWorker`) runs at startup and then every `Notifications:CheckInterval`
  (default 1 hour). It creates one `DUE_SOON` reminder per unpaid sale due within `Notifications:DueSoonDays`
  (default 2 days, including the due date) and one `OVERDUE` notification per unpaid sale past its due date.
  The BRD does not fix the lead time; 2 days is the documented default.
- Duplicates are prevented by the job's query and by unique indexes: one notification per (sale, type) and one per
  payment. If two runs overlap (for example two app instances), the run that hits the unique index discards its
  batch and queries again, so the other reminders are not lost; nothing is ever created twice. Fully paid sales
  get no reminders.
- A notification can only be addressed to the customer its sale or payment belongs to (composite foreign keys).
- A failed run (for example the database is unavailable) is logged and retried at the next interval; it never
  stops the application.
- Notifications are in-app only (no SMS, e-mail or WhatsApp). They are addressed to customers and read with the
  customer's own login (`GET /api/notifications` is Customer-only; other roles get 403).
- The background service is covered by an automated test that runs it on a real 5-second schedule: a failed run
  is logged and the service keeps running, a later run creates the notification, and later runs do not repeat it.

### Reports

- `from`/`to` (inclusive) filter credit sales by sale date and payments by payment date. Defaults: first day of
  the current month to today.
- `totalOutstanding` and `overdueOutstanding` are current values (as of today), not period-bound.
- All sums are computed by SQL Server on `decimal(18,2)` columns. `from` after `to` returns **400**.
- `GET /api/reports/details` returns `shopName`, `summary` (same fields as `/summary`, computed from exactly the
  rows returned, so the summary and the report totals always agree), the row lists `sales`,
  `payments`, `outstanding`, `overdue`, their totals (`salesTotal`, `salesPaidTotal`, `salesOutstandingTotal`,
  `paymentsTotal`, `cashTotal`, `upiTotal`, `outstandingTotal`, `outstandingOverdueTotal`, `overdueTotal`),
  `generatedAtUtc` and `timeZoneId`.
  - Sales: sale id, sale date, due date, customer, total, paid, outstanding, status (by sale date, then id).
  - Payments: payment id, payment date, customer, method, amount.
  - Outstanding: customers with a balance > 0, with credit limit, available credit and overdue amount.
  - Overdue: unpaid sales past their due date, with days overdue.

### Report export (PDF and Excel)

- `GET /api/reports/export` uses the same service, queries, filters, defaults and Shopkeeper-only authorization
  as `/summary` and `/details`; the files contain exactly the `/details` data. No totals are recalculated in the
  renderers.
- Response: **200** with the file as an attachment.
  - PDF: `Content-Type: application/pdf`.
  - Excel: `Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`.
  - File name: `ShopMate_{Report}_{from}_{to}.{pdf|xlsx}`, for example `ShopMate_Sales_2026-12-01_2026-12-20.xlsx`.
- Errors: missing or unknown `format`/`report`, an invalid date or `from` after `to` → **400**; no token → **401**;
  Admin, Staff or Customer → **403**.
- Every file shows the shop name, report title, period, the "balances as of" date and the generation time in the
  shop time zone. Money uses two decimals with thousands separators (`#,##0.00`, no currency symbol); dates use
  `yyyy-MM-dd`.
- PDF: A4 landscape; header block, summary table, one table per report with a totals row, page numbers. An empty
  report shows "No records" instead of an empty table.
- Excel: sheet `Summary` (header and summary figures), then `Sales`, `Payments`, `Outstanding` and `Overdue`
  (`report=all`) or only the selected one. Each sheet has a bold heading row, frozen header and autofilter, and
  a totals row. Money and counts are numeric cells and dates are date cells (not text); totals are stored as
  values, not formulas.

### Authentication rules

- Passwords: at least 8 characters with an upper-case letter, a lower-case letter and a digit. Stored only as
  Identity password hashes.
- 5 failed logins lock the account for 15 minutes; parallel wrong-password attempts are all counted. All login
  failures (unknown email, inactive or locked account, wrong password) return the same 401 response, and unknown or
  inactive accounts still cost one password-hash check, so response times do not reveal which emails exist.
- Tokens are validated for signature (HS256 only), issuer, audience and expiry (60 minutes by default,
  30 seconds clock skew). A token must also carry the user id, the security-stamp hash and exactly one known role;
  otherwise it is rejected with 401.
- Logout, deactivation, password reset and password change revoke all existing tokens. If the revocation cannot be
  saved (concurrent change to the account) the request returns **409** instead of reporting success.
- On every request the user must still be active (`ApplicationUser.IsActive`) and must not have logged out
  since the token was issued. Deactivating a user therefore rejects tokens already issued. The same check reads
  `MustChangePassword`; while it is set, only `/api/auth/*` is allowed (403 `PASSWORD_CHANGE_REQUIRED` otherwise).
- `ApplicationUser.IsActive` (login) is independent of `Customer.Status` (credit purchases): a blocked customer
  can still log in and see their account.

### Package versions

| Package | Version | Project |
|---|---|---|
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.16 | ShopMate.Data |
| Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 10.0.16 | ShopMate.Data |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 10.0.16 | ShopMate.Data |
| Microsoft.IdentityModel.JsonWebTokens | 8.19.2 | ShopMate.Data |
| Microsoft.Bcl.Cryptography (security pin, GHSA-jhxf-6qff-p2jg) | 10.0.16 | ShopMate.Data |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.16 | ShopMate.Server |
| Microsoft.EntityFrameworkCore.Design (development only) | 10.0.16 | ShopMate.Server |
| Swashbuckle.AspNetCore | 10.3.1 | ShopMate.Server |
| QuestPDF (PDF export; Community license, see below) | 2026.9.2 | ShopMate.Data |
| ClosedXML (Excel export, MIT) | 0.105.1 | ShopMate.Data |
| xunit / Microsoft.AspNetCore.Mvc.Testing / Microsoft.EntityFrameworkCore.InMemory / Moq | 2.9.3 / 10.0.16 / 10.0.16 / 4.20.72 | ShopMate.Tests |
| UglyToad.PdfPig (reads exported PDFs in tests) | 0.1.16 | ShopMate.Tests |

**QuestPDF license:** the code sets `QuestPDF.Settings.License = LicenseType.Community`. The Community license is
free only for organizations with annual gross revenue below USD 1 million (and for open-source and non-profit
use); larger organizations need a paid QuestPDF license. Check this before production use.

## Not implemented yet / known limitations

- No correction workflow: recorded sales and payments cannot be cancelled or reversed (not in the BRD).
- Password resets are performed by the Admin (Shopkeeper login) or the Shopkeeper (Staff and customer logins); there
  is no self-service "forgot password" e-mail flow (no e-mail infrastructure in the BRD).
- A forgotten Admin password cannot be recovered through the API (no account manages the Admin). Use the Identity
  tables directly (an administrator task); the bootstrap settings only create an Admin when none exists.
- Each application instance remembers in memory that the shop is initialized once the database confirms it. If the
  shop row were deleted with direct SQL, running instances would keep treating the shop as initialized until they
  restart (the API itself never deletes the shop).
- Exactly one Shopkeeper account exists (the initial one). The Admin can suspend, restore or reset it but cannot
  replace it with a different account; that would need a handover feature not in the BRD.
- Under heavy simultaneous use on the same customer, most competing requests receive 409 and must be retried
  by the client; there is no automatic server-side retry.
- Reports run several queries without a snapshot transaction. Within one `/details` response or exported file the
  summary and totals always match the rows; a separate `/summary` call made while a sale or payment is being saved
  can differ from it by that one operation.
- No request rate limiting. Account lockout limits password guessing per account; per-IP rate limiting (which
  also prevents someone from repeatedly locking a known account) belongs in the reverse proxy or can be added with
  ASP.NET Core's built-in rate limiter when a deployment target is chosen.
- Sign-ins, failed sign-ins and lockouts are written to the application log, not to `AuditLogs`; `AuditLogs`
  records changes to data and accounts.
- A failed CHECK or foreign-key constraint (only possible through a bug or direct SQL) returns a generic **500**;
  the application validates every rule before saving.
- Recorded sale and payment response balances are current values on idempotent replays (see above).
- Frontend limitations are listed in [`docs/FRONTEND.md`](docs/FRONTEND.md#known-limitations).

## Solution structure

```
ShopMate.sln
global.json                 Pins the .NET SDK version (10.0.405, latestFeature roll-forward)
src/
  ShopMate.Server/          Web API: Program.cs, controllers, API contracts (DTOs), middleware, auth and Swagger setup
  ShopMate.Business/        Entities, enums, business services and rules, repository interfaces, exceptions
                            (no EF Core, no HTTP, no Identity)
  ShopMate.Data/            DbContext, entity configurations, migrations, repositories, Identity and JWT implementation
tests/
  ShopMate.Tests/           Unit and integration tests
frontend/                   React + TypeScript + Vite client for all four roles (see docs/FRONTEND.md)
docs/
  FRONTEND-API.md           API reference for client developers
  FRONTEND.md               Frontend architecture, screens and verification
postman/                    Postman collection and environment
```

Project references:

```
ShopMate.Server  -> ShopMate.Business
ShopMate.Server  -> ShopMate.Data
ShopMate.Data    -> ShopMate.Business
ShopMate.Tests   -> ShopMate.Server
```

`ShopMate.Business` references no other project, so business rules stay independent of the database and HTTP.

## Prerequisites

- .NET SDK 10.0.x (`dotnet --version`)
- SQL Server (default local instance, Windows Authentication)
- `dotnet-ef` global tool 10.0.x

## Database

Development uses the `ShopMateDb_Dev` database on the local default SQL Server instance
(see `appsettings.Development.json`). The application does **not** create or migrate the database. Apply
migrations explicitly:

```powershell
dotnet ef database update --project src/ShopMate.Data --startup-project src/ShopMate.Server
```

On startup the application creates the four roles if they are missing.

Migrations:

| Migration | Change |
|---|---|
| `20261220143209_InitialCreate` | Schema |
| `20261220163841_AddIdempotencyKeys` | Idempotency columns, unique indexes and CHECK constraints on `CreditSales` and `Payments` |
| `20261220170619_RequireIdempotencyKeys` | Idempotency columns `NOT NULL`, unfiltered unique indexes, CHECK `LEN(key) > 0 AND LEN(hash) = 64` (applied while both tables were empty) |
| `20261220174346_AddCreditLimitHistory` | `CreditLimitHistory` table, `NO ACTION` FKs to `Customers` and `AspNetUsers`, CHECKs (limits ≥ 0, previous ≠ new), index `(CustomerId, ChangedAt DESC, Id DESC)` |
| `20261220182307_HardenConstraints` | CHECKs limiting `Customers.Status`, `Products.Unit`, `CreditSaleItems.Unit`, `Payments.Method` to known values; `Notifications`: composite FKs (sale/payment must belong to the notified customer), unique (sale, type) and unique payment, CHECK `IsRead`/`ReadAt`; unique first credit-limit assignment per customer; binary collation for idempotency keys; index `Payments (CustomerId, PaymentDate, Id)` |
| `20261220191805_AddInitialShopkeeper` | Nullable `Shops.ShopkeeperUserId` (concurrency token), index and `NO ACTION` FK to `AspNetUsers` |
| `20261221093330_RequireCustomerLoginAndPasswordChange` | `Customers.UserId` `NOT NULL` with unfiltered unique index `UX_Customers_UserId` (stops with error 50001 if a customer without a login exists; FK dropped and re-created around the change); `AspNetUsers.MustChangePassword bit NOT NULL DEFAULT 0` |

A separate, pre-existing `ShopMateDb` database on the same server is not used by this project and must not
be modified.

## Configuration and secrets

Do not commit secrets. `appsettings.json` contains only non-secret settings: `Jwt:Issuer`, `Jwt:Audience`,
`Jwt:AccessTokenMinutes`, `Shop:TimeZoneId` (default `Asia/Kolkata`), `Notifications:DueSoonDays` (default 2,
range 0–7), `Notifications:CheckInterval` (default `01:00:00`, minimum 5 seconds) and
`Notifications:BackgroundEnabled`. Invalid values stop the application at startup.

Secrets go in User Secrets (Development) or environment variables (other environments):

| Setting | Required | Environment variable |
|---|---|---|
| `Jwt:SigningKey` (at least 32 bytes) | Yes. The app refuses to start without it. | `Jwt__SigningKey` |
| `AdminBootstrap:Email` | Only to create the first Admin | `AdminBootstrap__Email` |
| `AdminBootstrap:Password` | Only to create the first Admin | `AdminBootstrap__Password` |
| `ConnectionStrings:DefaultConnection` | Outside Development | `ConnectionStrings__DefaultConnection` |

Development setup:

```powershell
# A random signing key (64 bytes, base64)
$bytes = New-Object byte[] 64; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project src/ShopMate.Server

# First Admin account (created at the next startup only if no Admin exists yet)
dotnet user-secrets set "AdminBootstrap:Email" "you@example.com" --project src/ShopMate.Server
# Prompts for the password so it never appears in the command line or PowerShell history
$secure = Read-Host "Admin password" -AsSecureString
dotnet user-secrets set "AdminBootstrap:Password" ([Net.NetworkCredential]::new('', $secure).Password) --project src/ShopMate.Server
Remove-Variable secure
```

The Admin is created once. Changing the bootstrap settings later does not modify or replace an existing Admin,
so the bootstrap password can be removed from User Secrets after the first successful startup.

## Build, test and run

```powershell
dotnet build ShopMate.sln
dotnet test ShopMate.sln
dotnet run --project src/ShopMate.Server --launch-profile http
```

`dotnet test` runs the unit tests and the API integration tests on the EF Core in-memory provider (no database
needed). The SQL Server tests (`tests/ShopMate.Tests/Integration/SqlServer`: constraints, rounding, transactions
and rollback, row-version conflicts, simultaneous sales, payments and duplicate requests, product changes during
a sale, overlapping reminder runs, financial reconciliation) are skipped unless a connection string is set:

```powershell
$env:SHOPMATE_SQLSERVER_TESTS = 'Server=localhost;Database=ShopMateDb_Test;Trusted_Connection=True;TrustServerCertificate=True'
dotnet test ShopMate.sln
Remove-Item Env:SHOPMATE_SQLSERVER_TESTS
```

They run only against the temporary `ShopMateDb_Test` database (any other name is refused, so `ShopMateDb` and
`ShopMateDb_Dev` are never touched). The fixture creates it from the migrations when the tests start (dropping a
leftover copy from an aborted run first) and drops it when they finish, also after failures.

| URL (http profile) | Available in |
|---|---|
| http://localhost:5034/swagger | Development only |
| http://localhost:5034/swagger/v1/swagger.json | Development only |
| http://localhost:5034/health | All environments |

In Swagger, call `POST /api/auth/login`, click **Authorize**, and paste the `accessToken`.

### Postman

`postman/ShopMate.postman_collection.json` walks the BRD workflows in order: setup, authentication, Staff,
customers, products, sales, payments, ledger and dues, notifications, reports and exports, and access checks.
Every request has tests for the expected status code and the key fields. It covers the role checks of scenarios
4–6, 20–21, 24, 28 and 33–35, the idempotent replay of a sale, and the customer first-login flow (login returns
`mustChangePassword: true`, other APIs return 403 `PASSWORD_CHANGE_REQUIRED`, change password, old token rejected,
log in again; a Shopkeeper reset requires the change again). 66 requests in total. Tokens, ids and Idempotency-Keys are stored in
collection variables by the requests' scripts.

1. Import the collection and `postman/ShopMate.local.postman_environment.json`, then select the environment.
2. Set `baseUrl` (default `http://localhost:5034`), `adminEmail` and `adminPassword` (the bootstrap Admin from
   User Secrets), and `shopkeeperEmail` and `shopkeeperPassword` (the initial Shopkeeper the collection creates on
   the first run, or the existing one on later runs). The files contain no credentials.
3. Run the collection in order (Collection Runner, or `npx newman run postman/ShopMate.postman_collection.json
   -e postman/ShopMate.local.postman_environment.json --env-var adminPassword=...`).

Staff and customer accounts get new unique emails and generated passwords on every run. Shop initialization and
initial-Shopkeeper creation accept 201 (first run) or 409 (already done), so the collection can be re-run against
the same database.

## Frontend

The React client lives in `frontend/` (React 19, TypeScript, Vite, Tailwind CSS, shadcn/ui-style components,
TanStack Query, React Hook Form + Zod). It needs Node.js 20.19+ or 22.12+ (verified with Node 26) and talks to the API through
the Vite proxy, so the backend needs no CORS configuration.

Run both (two terminals):

```powershell
# Terminal 1: backend on http://localhost:5034 (ShopMateDb_Dev, User Secrets as described above)
dotnet run --project src/ShopMate.Server --launch-profile http

# Terminal 2: frontend on http://localhost:5173 (proxies /api and /health to the backend)
cd frontend
npm install
npm run dev
```

Open http://localhost:5173 and log in with the bootstrap Admin.

> **First run on an empty database:** an Admin exists only after `AdminBootstrap:Email` and
> `AdminBootstrap:Password` are set (see [Configuration and secrets](#configuration-and-secrets)) and the backend
> has started once. Without them, and with no Admin in the database, nobody can sign in. `Jwt:SigningKey` is
> required as well. This repository does not set these values for you.

To point the proxy at another backend address,
copy `frontend/.env.example` to `frontend/.env.local` and set `VITE_API_PROXY_TARGET`.

| Command (in `frontend/`) | Purpose |
|---|---|
| `npm run dev` | Development server with hot reload |
| `npm run typecheck` | TypeScript check (strict) |
| `npm run lint` | ESLint |
| `npm test` | Unit tests (Vitest) for money/quantity rules, cart totals and price checks, idempotency keys and uncertain failures, errors, session, dates, paging |
| `npm run build` | Type check and production build into `frontend/dist` |
| `npm run preview` | Serve the production build on http://localhost:4173 (same proxy) |

In production, serve `frontend/dist` and the API under one host (for example a reverse proxy that sends `/api` to
the backend and everything else to the static files, with a fallback to `index.html` for client-side routes).
Send the security headers listed in [`docs/FRONTEND.md`](docs/FRONTEND.md#security-headers-production)
(Content-Security-Policy, `nosniff`, `X-Frame-Options`, referrer and permissions policies) and serve over HTTPS;
`npm run preview` applies the same headers, and the browser tests run against them.

## HTTPS in production

- Outside Development the app sends `Strict-Transport-Security: max-age=31536000` (one year) on HTTPS responses
  (`UseHsts`; never for `localhost`). HTTP requests are redirected to HTTPS when an HTTPS port is known.
- Configure Kestrel with a certificate and set `ASPNETCORE_HTTPS_PORTS` (for example `443`), or terminate TLS
  at a reverse proxy. `X-Forwarded-For` and `X-Forwarded-Proto` are honoured only from a proxy on the same machine
  (loopback). For a proxy on another host, add its address to `ForwardedHeadersOptions.KnownProxies` in
  `Program.cs`.
- Never send JWTs over plain HTTP outside local development.
