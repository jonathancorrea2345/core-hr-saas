# Core HR SaaS

Multi-tenant human resources system: companies manage their employees, organizational structure and org chart. In Spanish and English.

> **Status: in development.** There are no usable features yet, and data isolation between companies is not implemented. Do not store real data.

## Progress

Delivery 1, foundation:

| Task | Status |
|---|---|
| Solution structure and layer dependency tests | Done |
| Database schema, migration and roles | Done |
| Tenant isolation (query filters and Row-Level Security) | Pending |
| API health and web status page | Pending |
| Docker Compose environment | Pending |
| Continuous integration | Pending |

Later deliveries: companies and authentication, departments and positions, employees, org chart, CSV import.

## Technology

- .NET 10: ASP.NET Core API and Blazor Web App
- PostgreSQL with Entity Framework Core
- Clean Architecture, TDD with xUnit and Testcontainers

Planned: ASP.NET Core Identity, Docker Compose, Mailpit.

## Requirements

- .NET SDK 10.0.404 or a later 10.0 feature band
- Docker, running (the integration tests start PostgreSQL)
- Visual Studio 2026 if you use Visual Studio; 2022 does not support .NET 10

## Build and test

```bash
git clone https://github.com/jonathancorrea2345/core-hr-saas.git
cd core-hr-saas
dotnet build
dotnet test
```

Running the whole system locally will be possible once the Docker Compose environment is added.

## Structure

```text
src/
  CoreHr.Domain          Entities and business rules
  CoreHr.Application     Use cases
  CoreHr.Infrastructure  Persistence
  CoreHr.Api             HTTP API
  CoreHr.Contracts       Types shared by API and web
  CoreHr.Web             Blazor web app
tests/                   Domain, architecture and integration tests
deploy/                  Database scripts
```

## Documentation

- [Requirements](docs/requirements.md)
- [Technical design](docs/design.md)
- [Current delivery: specification and tasks](odd/tasks/solution-foundation.md)
