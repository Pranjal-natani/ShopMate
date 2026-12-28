# ShopMate – Smart Shop Credit & Recovery Management System

ShopMate is a single-shop credit management system that helps retailers manage customers, products, credit sales, payments, outstanding balances and due dates. Customers can access their own purchase history, payments and outstanding dues.

## Technology Stack

| Layer | Technologies |
|---|---|
| Backend | .NET 10, ASP.NET Core Web API, C# |
| Database | SQL Server, Entity Framework Core 10 |
| Authentication | ASP.NET Core Identity, JWT |
| Frontend | React 19, TypeScript 6, Vite 8 |
| UI | Tailwind CSS 4, Radix UI |
| Data management | TanStack Query, Axios |
| Testing | xUnit, Moq, Vitest, React Testing Library |
| Reports | QuestPDF, ClosedXML |

## Project Features

- **Shop Management:** Admin initializes the shop and creates the Shopkeeper account.
- **Staff Management:** Shopkeeper manages Staff accounts and permissions.
- **Customer Management:** Register customers, manage profiles, credit limits and account status.
- **Product Management:** Maintain product details, selling prices and units of measurement.
- **Credit Sales:** Record itemized sales with decimal quantities and automatic credit-limit validation.
- **Payment Management:** Record Cash and UPI payments with FIFO allocation.
- **Customer Ledger:** Track purchases, payments, outstanding balances and dues.
- **Due-date Tracking:** Every credit sale has a fixed due date of seven calendar days after the sale.
- **Notifications:** In-app notifications and due-date reminders.
- **Reports:** Generate sales, payment and outstanding balance reports in PDF and Excel.
- **Audit History:** Maintain records of important changes, sale corrections and payment reversals.

## Architecture

ShopMate follows a layered backend architecture.

```text
ShopMate
│
├── src/
│   ├── ShopMate.Server/     ASP.NET Core API
│   ├── ShopMate.Business/   Entities, services and business rules
│   └── ShopMate.Data/       EF Core, SQL Server and Identity
│
├── tests/
│   └── ShopMate.Tests/      Backend automated tests
│
├── frontend/                React application
│
├── docs/                    Project documentation
│
└── postman/                 API collection
```

The backend projects follow these dependencies:

```text
ShopMate.Server
    ├── ShopMate.Business
    └── ShopMate.Data
             └── ShopMate.Business
```

The Business layer remains independent of database and HTTP implementation details.

## User Roles

| Role | Responsibilities |
|---|---|
| Admin | Initialize shop and manage the Shopkeeper account. |
| Shopkeeper | Manage customers, products, staff, sales, payments and reports. |
| Staff | Search customers, check available credit and record credit sales. |
| Customer | View personal purchases, payments, dues and notifications. |

## Branches and Implementation Status

Development is currently maintained across three branches:

| Branch | Implementation |
|---|---|
| `main` | Backend foundation, domain entities, Identity setup and initial database migration. |
| `feature/backend-foundation` | Backend services, APIs, JWT authentication, reports, notifications, migrations and backend tests. |
| `feature/frontend` | React application, frontend tests, documentation and Postman collection. |

The two feature branches have not yet been merged into `main`.

To run the complete application, use the backend from `feature/backend-foundation` and the frontend from `feature/frontend`.

## Prerequisites

- .NET SDK 10.0.405 or compatible .NET 10 SDK.
- SQL Server (LocalDB, Express or Developer edition).
- Node.js and npm.
- EF Core CLI (`dotnet-ef`).

## Getting Started

### 1. Clone the repository

```bash
git clone <repository-url>
cd ShopMate
```

### 2. Get the backend

```bash
git checkout feature/backend-foundation
dotnet restore
```

### 3. Configure secrets

Configure the JWT signing key and initial Admin credentials using .NET User Secrets:

```bash
cd src/ShopMate.Server

dotnet user-secrets set "Jwt:SigningKey" "<your-secret-key>"
dotnet user-secrets set "AdminBootstrap:Email" "<admin-email>"
dotnet user-secrets set "AdminBootstrap:Password" "<admin-password>"

cd ../..
```

Never commit credentials or production secrets.

### 4. Configure the database

Configure the SQL Server connection string using local development settings or environment variables.

Apply migrations:

```bash
dotnet ef database update --project src/ShopMate.Data --startup-project src/ShopMate.Server
```

### 5. Run the backend

```bash
dotnet build ShopMate.sln
dotnet run --project src/ShopMate.Server --launch-profile http
```

Backend URLs:

- Swagger: `http://localhost:5034/swagger`
- Health check: `http://localhost:5034/health`

### 6. Run the frontend

Use a separate clone or worktree checked out to `feature/frontend`. From its `frontend/` directory:

```bash
npm install
npm run dev
```

The frontend development server runs at `http://localhost:5173` and proxies API requests to the backend.

## Testing

### Backend

From the backend branch:

```bash
dotnet test tests/ShopMate.Tests/ShopMate.Tests.csproj
```

SQL Server integration tests are opt-in and use a separate `ShopMateDb_Test` database.

### Frontend

From the frontend branch, inside `frontend/`:

```bash
npm test
npm run typecheck
npm run lint
npm run build
```

## Important Business Rules

- Available credit = Credit limit − Outstanding balance.
- Only active customers can make credit purchases.
- Sale prices and totals are calculated by the backend.
- Product quantities support decimals where applicable.
- Credit sales have a fixed seven-day payment period.
- Payments are allocated using FIFO (oldest sale first).
- Sales and payments use idempotency keys to prevent duplicate operations.
- Financial records maintain correction and reversal history.
- Inventory tracking and online payment gateway integration are outside the current project scope.

## Security

- JWT-based authentication and role-based authorization.
- Password hashing through ASP.NET Core Identity.
- Sensitive configuration stored using User Secrets or environment variables.
- Server-side validation of financial operations.
- Audit logging for important business changes.

---

**ShopMate** – Simplifying retail credit management and payment recovery.