# ShopMate API – Frontend Integration Reference

Reference for building the React client against the ShopMate backend. The backend README describes the business
rules in more detail; this document lists what a client sends and receives.

## 1. Base URL and Swagger

| Item | Value |
|---|---|
| Base URL (local, `http` launch profile) | `http://localhost:5034` |
| Swagger UI (Development only) | `http://localhost:5034/swagger` |
| OpenAPI JSON (Development only) | `http://localhost:5034/swagger/v1/swagger.json` |
| Health check (anonymous) | `GET /health` → `Healthy` (200) or `Unhealthy` (503) |

All API paths start with `/api`. Request and response bodies are JSON with camelCase property names.

**Cross-origin calls:** the backend does not enable CORS. During development, let the frontend dev server proxy
`/api` to `http://localhost:5034` (for example Vite `server.proxy`), so the browser only talks to one origin. In
production, serve the frontend and the API under the same host (reverse proxy). If a separate origin is needed,
CORS has to be added to the backend first.

## 2. Authentication

### Login

`POST /api/auth/login` (anonymous)

```json
{ "email": "owner@example.com", "password": "Secret123" }
```

200:

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs...",
  "tokenType": "Bearer",
  "expiresAt": "2026-12-21T11:00:00+00:00",
  "role": "SHOPKEEPER",
  "mustChangePassword": false
}
```

- `role` is one of `ADMIN`, `SHOPKEEPER`, `STAFF`, `CUSTOMER`.
- Every login failure (unknown email, wrong password, inactive or locked account) returns the same **401**.
  5 failed attempts lock the account for 15 minutes.
- An empty or malformed body returns **400**.

### Using the token

Send `Authorization: Bearer <accessToken>` on every other request.

- Tokens are valid for 60 minutes (`expiresAt`). There is no refresh token: when a request returns **401**, clear
  the stored token and show the login page.
- The server checks the account on every request. Logout, a password change, a password reset or deactivation
  revoke all of the user's existing tokens immediately (they return 401).

### Own account

| Request | Response |
|---|---|
| `GET /api/auth/me` | 200 `UserResponse` (below) |
| `POST /api/auth/logout` | 204; all of the user's tokens stop working |
| `POST /api/auth/change-password` `{ "currentPassword", "newPassword" }` | 204; all tokens revoked, log in again |

`UserResponse`: `id`, `fullName`, `email`, `role`, `isActive`, `createdAt`, `isLockedOut`, `mustChangePassword`.

Password policy: at least 8 characters with an upper-case letter, a lower-case letter and a digit. A wrong
`currentPassword` returns 400 and counts as a failed login attempt.

### First-login flow (customers)

A customer login created at registration, or after the Shopkeeper resets it, must change its password first.

1. Login returns `mustChangePassword: true`.
2. Show the change-password screen. Until the password is changed, every API outside `/api/auth/*` returns
   **403** with `code: "PASSWORD_CHANGE_REQUIRED"`:

   ```json
   {
     "type": "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
     "title": "Password change required",
     "status": 403,
     "detail": "...",
     "code": "PASSWORD_CHANGE_REQUIRED",
     "traceId": "..."
   }
   ```

3. `POST /api/auth/change-password` → 204. The token used for it is now revoked.
4. Log in again with the new password; `mustChangePassword` is now `false`.

Staff, Shopkeeper and Admin logins are never forced to change their password.

## 3. Roles

| Role | Uses |
|---|---|
| `ADMIN` | Shop setup and the Shopkeeper login only |
| `SHOPKEEPER` | Everything in the shop: Staff, customers, products, sales, payments, ledger, reports |
| `STAFF` | Customer lookup, products (read), record and view credit sales |
| `CUSTOMER` | Own record, ledger, dues, sales and notifications |

Suggested routing after login: `ADMIN` → setup pages, `SHOPKEEPER` → dashboard, `STAFF` → sales counter,
`CUSTOMER` → own account (after the first-login password change).

## 4. Setup sequence

1. Admin: `POST /api/admin/shop` `{ "name", "address"?, "phone"? }` → 201 `ShopResponse`.
2. Admin: `POST /api/admin/shopkeeper` `{ "fullName", "email", "password" }` → 201 `UserResponse`.
3. The Shopkeeper logs in and runs the shop.

Until step 1 is done, every API except `/api/auth/*`, `/api/admin/*` and `GET /api/shop` returns **409**
("The shop has not been initialized yet"). Step 2 returns 409 before step 1 and when the Shopkeeper already
exists. Step 1 returns 409 when the shop already exists. `GET /api/shop` returns 404 before initialization, which
the Admin UI can use to decide whether to show the setup form.

`ShopResponse`: `shopId`, `name`, `address`, `phone`, `timeZone`, `initializedAt`, `initializedOn`.

## 5. Endpoints by module

Status codes are 200 unless noted. "Own" means a Customer may only use their own customer id (others → 404).

### Admin (role `ADMIN`)

| Method and path | Body | Response |
|---|---|---|
| `POST /api/admin/shop` | `name`, `address?`, `phone?` | 201 `ShopResponse` |
| `POST /api/admin/shopkeeper` | `fullName`, `email`, `password` | 201 `UserResponse` |
| `GET /api/admin/shopkeeper` | | `UserResponse` (404 before creation) |
| `POST /api/admin/shopkeeper/deactivate` | | `UserResponse` |
| `POST /api/admin/shopkeeper/activate` | | `UserResponse` |
| `POST /api/admin/shopkeeper/reset-password` | `newPassword` | `UserResponse` (also clears a lockout) |

### Shop and Staff

| Method and path | Roles | Body / query | Response |
|---|---|---|---|
| `GET /api/shop` | any | | `ShopResponse` |
| `POST /api/shop/staff` | Shopkeeper | `fullName`, `email`, `password` | 201 `UserResponse` |
| `GET /api/shop/staff?isActive=&search=` | Shopkeeper | | `UserResponse[]` (max 200) |
| `GET /api/shop/staff/{id}` | Shopkeeper | | `UserResponse` |
| `POST /api/shop/staff/{id}/deactivate`, `/activate` | Shopkeeper | | `UserResponse` |
| `POST /api/shop/staff/{id}/reset-password` | Shopkeeper | `newPassword` | `UserResponse` |

### Customers

| Method and path | Roles | Body / query | Response |
|---|---|---|---|
| `POST /api/customers` | Shopkeeper | `name`, `phone`, `creditLimit`, `email`, `password` | 201 `CustomerResponse` |
| `GET /api/customers?search=&page=&pageSize=` | Shopkeeper, Staff | name or phone search | `CustomerSearchResponse` (paged) |
| `GET /api/customers/{id}` | Shopkeeper, Staff, Customer (own) | | `CustomerResponse` |
| `GET /api/customers/me` | Customer | | `CustomerResponse` (gives the customer id) |
| `PUT /api/customers/{id}` | Shopkeeper | `name`, `phone` | `CustomerResponse` |
| `PATCH /api/customers/{id}/credit-limit` | Shopkeeper | `creditLimit` | `CustomerResponse` |
| `PATCH /api/customers/{id}/status` | Shopkeeper | `status`: `ACTIVE`, `BLOCKED`, `INACTIVE` | `CustomerResponse` |
| `POST /api/customers/{id}/reset-password` | Shopkeeper | `newPassword` | 204 (customer must change it at next login) |
| `GET /api/customers/{id}/credit-limit-history?page=&pageSize=` | Shopkeeper | | `CreditLimitHistoryResponse` (paged) |
| `GET /api/customers/{id}/ledger` | Shopkeeper, Customer (own) | | `LedgerResponse` |
| `GET /api/customers/{id}/dues` | Shopkeeper, Customer (own) | | `DuesResponse` |

- `CustomerResponse`: `customerId`, `name`, `phone`, `creditLimit`, `outstanding`, `availableCredit`, `status`,
  `hasLoginAccount` (always `true`), `createdAt`.
- `CreditLimitHistoryResponse`: `customerId`, `page`, `pageSize`, `totalCount`, `totalPages`, `items[]` with
  `id`, `previousCreditLimit` (null for the first assignment), `newCreditLimit`, `changedByUserId`,
  `changedByName`, `changedAt`. Newest first.
- `LedgerResponse`: `customerId`, `name`, `phone`, `status`, `creditLimit`, `outstanding`, `availableCredit`,
  `overdueAmount`, `asOf`, `purchases[]` (`SaleDetailResponse`), `payments[]` (`PaymentResponse`).
- `DuesResponse`: `customerId`, `asOf`, `totalOutstanding`, `overdueAmount`, `dueSoonAmount`, `sales[]` with
  `saleId`, `saleDate`, `dueDate`, `totalAmount`, `paidAmount`, `outstandingAmount`, `status`, `dueStatus`
  (`PAID`, `UPCOMING`, `DUE_SOON`, `OVERDUE`), `daysUntilDue` (negative when overdue). Ordered by due date.

### Products

| Method and path | Roles | Body / query | Response |
|---|---|---|---|
| `POST /api/products` | Shopkeeper | `name`, `sellingPrice`, `unit` (default `PIECE`) | 201 `ProductResponse` |
| `GET /api/products?search=` | Shopkeeper, Staff | | `ProductResponse[]` (active only) |
| `GET /api/products/{id}` | Shopkeeper, Staff | | `ProductResponse` (also deactivated) |
| `PUT /api/products/{id}` | Shopkeeper | `name`, `sellingPrice`, `unit` | `ProductResponse` |
| `POST /api/products/{id}/deactivate` | Shopkeeper | | `ProductResponse` (cannot be undone) |

`ProductResponse`: `productId`, `name`, `unit` (`KG`, `GRAM`, `LITRE`, `PIECE`, `PACKET`), `sellingPrice`,
`isActive`, `createdAt`, `updatedAt`.

### Credit sales

| Method and path | Roles | Body / query | Response |
|---|---|---|---|
| `POST /api/sales` | Shopkeeper, Staff | `customerId`, `items[{ productId, quantity }]`; header `Idempotency-Key` | 201 `RecordedSaleResponse` |
| `GET /api/sales/{id}` | Shopkeeper, Staff, Customer (own) | | `SaleDetailResponse` |
| `GET /api/sales?customerId=&from=&to=` | Shopkeeper, Staff | dates `yyyy-MM-dd` | `SaleSummaryResponse[]` (newest first, max 200) |

Example request:

```http
POST /api/sales
Authorization: Bearer <token>
Idempotency-Key: 3f2a1c9e-6b1d-4c8e-9a51-0f1d2c3b4a59
Content-Type: application/json

{ "customerId": 12, "items": [ { "productId": 3, "quantity": 1.5 }, { "productId": 7, "quantity": 2 } ] }
```

- `RecordedSaleResponse`: `saleId`, `customerId`, `saleDate`, `dueDate`, `totalAmount`, `status`, `items[]`,
  `customerOutstanding`, `customerAvailableCredit`.
- `SaleDetailResponse`: `saleId`, `customerId`, `saleDate`, `dueDate`, `totalAmount`, `paidAmount`,
  `outstandingAmount`, `status` (`UNPAID`, `PARTIALLY_PAID`, `PAID`), `isOverdue`, `items[]`, `allocations[]`
  (`paymentId`, `paymentDate`, `method`, `amount`).
- `SaleSummaryResponse`: the detail fields without `items` and `allocations`.
- Item: `productId`, `productName`, `unit`, `unitPrice`, `quantity`, `lineTotal`.
- Prices and totals come from the server. Do not send them; show the values returned.

### Payments

| Method and path | Roles | Body | Response |
|---|---|---|---|
| `POST /api/payments` | Shopkeeper | `customerId`, `amount`, `method` (`CASH`, `UPI`), `paymentDate?`; header `Idempotency-Key` | 201 `RecordedPaymentResponse` |

`RecordedPaymentResponse`: `paymentId`, `customerId`, `amount`, `method`, `paymentDate`,
`outstandingAfterPayment`, `allocations[]` (`saleId`, `amount`, oldest sale first), `message`.
`PaymentResponse` (in the ledger): `paymentId`, `amount`, `method`, `paymentDate`, `recordedAt`, `allocations[]`.

### Notifications (role `CUSTOMER`)

| Method and path | Response |
|---|---|
| `GET /api/notifications?unreadOnly=true` | `NotificationResponse[]` (newest first, max 100) |
| `POST /api/notifications/{id}/read` | `NotificationResponse` |
| `POST /api/notifications/read-all` | `{ "markedAsRead": 3 }` |

`NotificationResponse`: `notificationId`, `type` (`SALE_RECORDED`, `PAYMENT_RECORDED`, `DUE_SOON`, `OVERDUE`),
`message`, `saleId`, `paymentId`, `isRead`, `createdAt`, `readAt`. Notifications are created on the server; poll
this endpoint (there is no push channel).

### Reports (role `SHOPKEEPER`)

| Method and path | Response |
|---|---|
| `GET /api/reports/summary?from=&to=` | `ReportSummary` |
| `GET /api/reports/details?from=&to=` | `ReportBundle` |
| `GET /api/reports/export?format=pdf\|xlsx&report=all\|sales\|payments\|outstanding\|overdue&from=&to=` | File download |

- `from`/`to` are inclusive `yyyy-MM-dd` dates; defaults: first day of the current month to today.
  `from` after `to` → 400.
- `ReportSummary`: `from`, `to`, `asOf`, `totalSales`, `salesCount`, `paymentsReceived`, `paymentsCount`,
  `cashReceived`, `upiReceived`, `totalOutstanding`, `overdueOutstanding`, `overdueSalesCount`,
  `customersWithOverdue`.
- `ReportBundle` (row fields: see Swagger): `shopName`, `summary`, `sales[]`, `payments[]`, `outstanding[]`, `overdue[]`, the totals
  (`salesTotal`, `salesPaidTotal`, `salesOutstandingTotal`, `paymentsTotal`, `cashTotal`, `upiTotal`,
  `outstandingTotal`, `outstandingOverdueTotal`, `overdueTotal`), `generatedAtUtc`, `timeZoneId`.
- Export: the endpoint needs the Bearer header, so a plain `<a href>` link does not work. Fetch it as a blob and
  save it with the name from `Content-Disposition`, for example `ShopMate_Sales_2026-12-01_2026-12-20.xlsx`.

## 6. Pagination

Paged endpoints: `GET /api/customers` (`pageSize` default 50) and `GET /api/customers/{id}/credit-limit-history`
(`pageSize` default 20). `page` starts at 1; `pageSize` is 1–100; other values return 400.

```json
{ "page": 1, "pageSize": 50, "totalCount": 134, "totalPages": 3, "items": [ ... ] }
```

Other lists are not paged and have the fixed maximum shown in the tables.

## 7. Errors

Every error is `application/problem+json` (RFC 9457 ProblemDetails):

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Bad Request",
  "status": 400,
  "detail": "The sale total exceeds the customer's available credit.",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-..."
}
```

Request validation errors (missing fields, wrong types) also contain `errors`, an object mapping field names to
messages. Show `detail` (or the `errors` messages) to the user and log `traceId`.

| Status | Meaning | Client action |
|---|---|---|
| 400 | Invalid input or a business rule was broken (credit limit, blocked customer, inactive product, payment above the balance, duplicate email) | Show the message |
| 401 | No token, expired or revoked token, or failed login | Go to the login page |
| 403 | The role may not use this API, or `code: "PASSWORD_CHANGE_REQUIRED"` | Hide the feature / go to change password |
| 404 | Not found, or outside the caller's scope (another customer's data) | Show "not found" |
| 409 | Shop not initialized; setup step already done; a concurrent change won (nothing was saved); `Idempotency-Key` reused for a different request | Reload and retry, or show the message |
| 500 | Unexpected error (no details outside Development) | Show a generic error with the `traceId` |

## 8. Idempotency (sales and payments)

- `POST /api/sales` and `POST /api/payments` require an `Idempotency-Key` header: 1–100 characters from letters,
  digits, `.`, `_`, `:`, `-`. Missing or invalid → 400.
- Generate a new key (for example `crypto.randomUUID()`) when the user starts a sale or payment, and reuse the
  same key when retrying that same submission (timeout, network error, double click).
- A retry with the same key and the same body returns 201 with the original record and the response header
  `Idempotent-Replayed: true`. Nothing is recorded twice.
- The same key with a different body returns 409. Use a new key for each new sale or payment.
- A 409 caused by a concurrent change means nothing was saved; retrying with the same key is safe.

## 9. Data formats

- **Enums:** upper-case strings (`ACTIVE`, `PARTIALLY_PAID`, `DUE_SOON`, `UPI`, `PACKET`); numbers are rejected.
- **Money:** JSON numbers with at most 2 decimals; values with more decimals are rejected, not rounded. Display
  with 2 decimals.
- **Quantities:** at most 3 decimals, greater than 0, at most 1,000,000; whole numbers only for `PIECE` and
  `PACKET` (decimals allowed for `KG`, `GRAM`, `LITRE`).
- **Dates** (`saleDate`, `dueDate`, `paymentDate`, `asOf`, `from`, `to`): `yyyy-MM-dd`, in the shop time zone
  (`GET /api/shop` → `timeZone`, default `Asia/Kolkata`). Do not convert them to the browser time zone.
- **Timestamps** (`createdAt`, `updatedAt`, `readAt`, `changedAt`, `recordedAt`, `expiresAt`): UTC ISO 8601
  (`...Z` or `+00:00`). Convert to local time only for display.
- **Phone:** 10–15 digits with an optional leading `+`; spaces and dashes are removed by the server.

## 10. Business rules the UI should reflect

- Sales are on credit only. The due date is always the sale date + 7 days and cannot be edited.
- A sale is rejected when the customer is not `ACTIVE` or its total exceeds `availableCredit`. Show
  `availableCredit` before the sale is submitted; the server makes the final check.
- `availableCredit` can be negative after the Shopkeeper lowers a credit limit.
- Payments: Shopkeeper only, `CASH` or `UPI`, greater than 0, at most the outstanding balance; `paymentDate`
  cannot be in the future. The server applies payments to the oldest unpaid sales first (FIFO).
- Recorded sales and payments cannot be edited or deleted.
- A `BLOCKED` or `INACTIVE` customer can still log in and view their history, and the Shopkeeper can still record
  their payments, but they cannot buy on credit.
- Staff cannot see the ledger, dues or payments and cannot record payments.
- Customers see only their own data; any other id returns 404.

## 11. Suggested frontend starting order

1. API client: base URL, Bearer header, ProblemDetails parsing, 401 → login, 403 `PASSWORD_CHANGE_REQUIRED` →
   change-password page.
2. Login, logout, `GET /api/auth/me` on start-up, and the change-password page (first-login flow).
3. Role-based routing (`ADMIN`, `SHOPKEEPER`, `STAFF`, `CUSTOMER`).
4. Admin setup (shop, then Shopkeeper), then the Shopkeeper and Staff screens, then the customer screens.
