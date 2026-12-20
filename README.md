# ShopMate – Smart Shop Credit & Recovery Management System

ShopMate is a single-shop backend for managing customers, credit limits, products, itemized credit sales,
payments (FIFO allocation), outstanding balances, due dates and customer account history.

Roles: Admin, Shopkeeper, Staff, Customer.

> **Status: Phase 1 – Backend Foundation.** The solution skeleton, database connection, Swagger, global
> error handling and a database health check are in place. No business features (entities, migrations,
> controllers, authentication) are implemented yet.

## Implemented

| Area | What exists | Where |
|---|---|---|
| Solution | Three-project layered solution, SDK pinned to .NET 10 | `ShopMate.sln`, `global.json` |
| Database connection | `ShopMateDbContext` registered with SQL Server (no entities yet) | `ShopMate.Data/Database/ShopMateDbContext.cs`, `ShopMate.Data/DependencyInjection.cs` |
| API documentation | Swagger UI and OpenAPI JSON, **Development only** | `ShopMate.Server/Extensions/SwaggerExtensions.cs` |
| Error handling | `BusinessException` → HTTP 400, any other exception → HTTP 500, both as `application/problem+json` with a `traceId`. Outside Development the 500 response hides exception details. | `ShopMate.Business/Exceptions/BusinessException.cs`, `ShopMate.Server/Middleware/ExceptionHandlingMiddleware.cs` |
| Health check | `GET /health` returns `Healthy` (200) or `Unhealthy` (503) based on a database connection check | `ShopMate.Data/DependencyInjection.cs`, `ShopMate.Server/Program.cs` |

### Package versions

| Package | Version | Project |
|---|---|---|
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.16 | ShopMate.Data |
| Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 10.0.16 | ShopMate.Data |
| Swashbuckle.AspNetCore | 10.3.1 | ShopMate.Server |

## Planned (not implemented yet)

- Entities: Shop, User, Customer, Product, CreditSale, CreditSaleItem, Payment, PaymentAllocation,
  Notification, AuditLog
- EF Core migrations
- ASP.NET Core Identity with JWT bearer authentication and role-based authorization
- Controllers and DTOs for the APIs in the requirements specification
- Credit sales with credit-limit validation, FIFO payment allocation, customer ledger, reports
- Due-date tracking and in-app notifications via `BackgroundService`
- Audit logging
- Level 2: credit-limit history, PDF/Excel report export
- Tests: xUnit and Moq (unit and integration)
- React frontend (later phase)

## Solution structure

```
ShopMate.sln
global.json                 Pins the .NET SDK version (10.0.405, latestFeature roll-forward)
src/
  ShopMate.Server/          Web API entry point: Program.cs, middleware, Swagger setup (controllers and DTOs later)
  ShopMate.Business/        Business exceptions (models, rules, services and interfaces later; no EF Core, no HTTP)
  ShopMate.Data/            DbContext and DI registration (entity configurations, migrations, repositories later)
```

Project references:

```
ShopMate.Server  -> ShopMate.Business
ShopMate.Server  -> ShopMate.Data
ShopMate.Data    -> ShopMate.Business
```

`ShopMate.Business` references no other project, so business rules stay independent of the database and HTTP.

## Prerequisites

- .NET SDK 10.0.x (`dotnet --version`)
- SQL Server (default local instance, Windows Authentication)
- `dotnet-ef` global tool 10.0.x, needed once migrations are added

## Database

Development uses the `ShopMateDb_Dev` database on the local default SQL Server instance
(see `appsettings.Development.json`). The application does **not** create the database: it must
already exist, and later it will be created and updated through EF Core migrations.

A separate, pre-existing `ShopMateDb` database on the same server is not used by this project and must not
be modified.

## Build and run

```powershell
dotnet build ShopMate.sln
dotnet run --project src/ShopMate.Server --launch-profile http
```

| URL (http profile) | Available in |
|---|---|
| http://localhost:5034/swagger | Development only |
| http://localhost:5034/swagger/v1/swagger.json | Development only |
| http://localhost:5034/health | All environments |

## Configuration and secrets

Do not commit secrets. Local development settings live in `appsettings.Development.json`
(Windows Authentication, so no password is stored). `appsettings.json` deliberately has no connection
string, so other environments must supply `ConnectionStrings__DefaultConnection` (environment variable or
user-secrets); the application fails at startup if it is missing.

Secrets added later, such as the JWT signing key and bootstrap Admin credentials, must go in
`dotnet user-secrets` or environment variables.
