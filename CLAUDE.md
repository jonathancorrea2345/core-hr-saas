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
- Code and documentation are written in English.

## Commands

```bash
dotnet build
dotnet test
```
