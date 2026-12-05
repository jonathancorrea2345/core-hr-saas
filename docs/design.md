# Core HR SaaS: Technical Design (v1)

Status: **Approved** (2026-12-05)

Requirements: [requirements.md](requirements.md)

## 1. Decisions

| Topic | Decision |
|---|---|
| Platform | .NET 10 (LTS) |
| Web | Blazor Web App; consumes the API only |
| UI components | MudBlazor, responsive layout; replaces the template's Bootstrap |
| API | ASP.NET Core |
| Database | PostgreSQL with Entity Framework Core |
| Tenancy | Shared tables with `tenant_id`, EF Core query filters and Row-Level Security |
| Authentication | ASP.NET Core Identity in the API; no SSO in v1 |

## 2. Solution structure

```text
src/
  CoreHr.Domain          Entities, value objects, business rules
  CoreHr.Application     Use cases and ports, organized by feature
  CoreHr.Infrastructure  EF Core, Identity, email, CSV
  CoreHr.Api             HTTP endpoints, authentication, authorization
  CoreHr.Contracts       Request and response types shared with the web
  CoreHr.Web             Blazor Web App
tests/
  CoreHr.Domain.Tests
  CoreHr.Application.Tests
  CoreHr.Api.IntegrationTests   Real PostgreSQL in containers
```

Dependencies point inward: Domain depends on nothing, Application on Domain, Infrastructure on Application. Api composes them. Web references Contracts only.

Features: Companies, Users, Employees, Organization, OrgChart.

## 3. Tenant isolation

- The tenant comes from the authenticated user, never from a request parameter.
- Opening a database connection sets the current tenant (`app.tenant_id`) for the Row-Level Security policies; it is empty when there is no tenant. A pooler that shares connections per transaction, such as PgBouncer in transaction mode, would require changing this.
- The application database role is not a superuser, does not own the tables and cannot bypass Row-Level Security. Migrations use a separate role.
- Unique constraints include `tenant_id`.
- Integration tests prove that one tenant cannot read or change another's data.

## 4. Containers

Everything runs in Docker, started with a single Docker Compose file.

| Service | Content |
|---|---|
| `web` | Blazor Web App |
| `api` | ASP.NET Core API |
| `db` | PostgreSQL with a persistent volume |
| `migrations` | One-off job that applies migrations with the migration role |
| `mail` | Mailpit: captures invitation and password recovery emails without delivering them (development only) |

Configuration and secrets come from environment variables and are never committed. v1 targets the local environment only; production deployment is out of scope for now. As a consequence, email goes to the local mail catcher, and HTTPS (NFR-02) uses a local development certificate.

## 5. Tooling choices

- Blazor render mode: Interactive Server, so API tokens stay on the server.
- Tests: xUnit, with Testcontainers for PostgreSQL.
- API documentation: OpenAPI.

## 6. Code quality

The solution follows Clean Architecture (section 2) and Clean Code.

- Names express business intent.
- Classes and methods have a single responsibility.
- Business rules live in Domain and Application, never in endpoints, UI or persistence.
- Abstractions are added only when there is a real need.
- Development follows TDD: a failing test first, then the code, then refactoring. Every business rule is covered.
- Shared analyzer and formatting settings (`.editorconfig`, nullable reference types, warnings as errors).

## 7. Delivery order

1. Solution skeleton, database and tenant isolation
2. Companies, users and authentication, including seed data for the initial Platform Admin and two demo companies with their Company Admins. Demo companies can be seeded in any environment, including production, when enabled by configuration; seeding can be repeated without duplicating data, uses fictitious data only, and takes passwords from environment variables, never from the repository. Migrations do not seed data.
3. Departments and positions
4. Employees, managers and history
5. Org chart
6. CSV import

The demo seed grows with the deliveries: companies and Company Admins (2), departments and positions (3), employees with their managers and history (4); the org chart (5) uses that data. Each demo company has about 15 to 25 employees in three hierarchy levels, and the two companies differ so that isolation is visible. All demo data is fictitious.

Audit, localization and privacy requirements apply from the first slice that touches them.
