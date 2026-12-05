# Core HR SaaS

Multi-tenant HR system. Read `docs/requirements.md` and `docs/design.md`; the work in progress is tracked in `odd/tasks/`.

## Layers

- `Domain` depends on nothing. `Application` depends on `Domain`. `Infrastructure` depends on `Application`.
- `Api` composes `Application`, `Infrastructure` and `Contracts`. `Web` references `Contracts` only and consumes the API.
- `Domain`, `Application` and `Contracts` have no package references.
- `ProjectDependencyTests` enforces these rules.

## Rules

- TDD: failing test first, then the code, then refactoring.
- Business rules live in `Domain` and `Application`.
- The tenant comes from the authenticated user, never from a request parameter. Every tenant-owned table has `tenant_id`, an EF Core query filter and a Row-Level Security policy.
- Do not test persistence with the EF Core in-memory provider; use real PostgreSQL.
- Add abstractions only when there is a real need.
- Code and documentation are written in English, except `README.md`, which is always in Spanish.

## Reviews

- Do not use gentle-ai reviews or gentle-ai review commands in this repository.
- Run the `/code-review` skill before integrating each delivery into `main`.
- Run the `/security-review` skill as well when a change touches tenant isolation, authentication, authorization or database permissions.

## Commands

```bash
dotnet build
dotnet test          # integration tests need Docker running
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project src/CoreHr.Infrastructure --output-dir Persistence/Migrations
```

Open the solution with Visual Studio 2026; Visual Studio 2022 does not support .NET 10.

## Database

- `deploy/db/init-roles.sql` creates `corehr_migrator` (owns the schema) and `corehr_app` (used by the API).
- Each migration that adds a table grants `corehr_app` only the data access it needs.
