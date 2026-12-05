# Feature: solution-foundation (delivery 1)

Objective: solution skeleton, containers, database and tenant isolation. Sources: `docs/requirements.md`, `docs/design.md`.
Branches: one per task (T3: `feature/tenant-isolation`), each merged into `main` when done and reviewed. Delivery: `ask-on-risk`. Tests: `dotnet test` (xUnit, Testcontainers).
Status: **T1, T2 and T3 done; T3 reviewed and merged into `main`; next T4**. L8 (2026-12-05, verbatim): "trabajemos hoy hasta t2". L13 (2026-12-05, verbatim): "antes de eso confirmo MudBlazor y el repositorio sigue publico".

## Specs

**S1 Solution structure.** All projects target .NET 10 (`net10.0`), with the SDK pinned in `global.json`. The projects and dependency directions of design section 2. An automated test fails if a forbidden reference is added. `.editorconfig`, nullable reference types and warnings as errors apply to every project; `.gitignore` excludes build output and secrets. A short project `CLAUDE.md` records layers and dependencies, TDD, tenant isolation, and build and test commands. Project skills are deferred until after deliveries 1 and 2.

**S2 Containers.** `docker compose up` on a clean machine with Docker starts `db`, `migrations`, `api`, `web` and `mail`. `api` starts only after `migrations` succeeds. Data survives a restart. Settings come from environment variables; `.env.example` is committed, `.env` is not. HTTPS uses a local development certificate. Mailpit's inbox is at `http://localhost:8025`.

**S3 Health.** The API exposes `GET /health`: success when the database is reachable, failure otherwise. The web home page shows the API status in Spanish or English. The web uses MudBlazor instead of the template's Bootstrap, and the page is responsive (NFR-08). OpenAPI is available in development.

**S4 Data model.** Only what is needed to prove isolation:

| Table | Columns | Rules |
|---|---|---|
| `companies` | `id`, `identifier`, `name`, `time_zone`, `default_language`, `status`, `created_at` | `identifier` unique |
| `departments` | `id`, `tenant_id`, `name`, `parent_id`, `created_at` | `tenant_id` references `companies`; parent belongs to the same tenant |

Timestamps are UTC. Department behavior (FR-11) belongs to delivery 3.

**S5 Tenant isolation (NFR-01).** Acceptance cases, run against real PostgreSQL, with companies A and B:

1. Acting as A, queries return only A's departments.
2. Acting as A, reading, updating or deleting a B department by id affects nothing.
3. Acting as A, inserting a row with B's `tenant_id` is rejected.
4. With EF query filters disabled, or using raw SQL, cases 1 to 3 still hold (Row-Level Security).
5. With no tenant set, no department is visible and inserts are rejected.
6. A reused pooled connection does not keep the previous tenant.
7. The application database role is not a superuser, does not own the tables and cannot bypass Row-Level Security.

Until authentication exists (delivery 2), tests supply the tenant. No endpoint accepts a tenant from the request.

**S6 Continuous integration.** A GitHub Actions workflow restores, builds and runs `dotnet test` on a Linux runner for every push and pull request. No deployment.

**Out of scope:** continuous deployment, authentication, company and department endpoints, audit, production deployment.

## Tasks

| ID | Task | Specs | Route | Status | Evidence |
|---|---|---|---|---|---|
| T1 | Solution, projects, quality settings, dependency test, `CLAUDE.md` | S1 | inline | done | Dependency test RED (4 failed), GREEN (9 passed); build 0 warnings, 0 errors; commit "chore: scaffold solution" |
| T2 | Entities, EF Core mapping, migrations, database roles | S4, S5.7 | inline | done | RED (types missing), GREEN: 8 domain, 11 integration on PostgreSQL 18; commit "feat: add database schema and roles". Independent verification passed with T3 (L18). Row-Level Security arrives in T3. |
| T3 | Tenant context, query filters, Row-Level Security, isolation tests | S5 | inline | done | RED: 10 isolation tests failed; GREEN: 41 tests pass, build 0 warnings; commit bc4898f; independent verification of S4 and S5 passed (L18) |
| T4 | API health, OpenAPI, web status page in both languages | S3 | inline | pending | |
| T5 | Dockerfiles, Compose, environment settings, certificate, README | S2 | inline | pending | |
| T6 | GitHub Actions CI workflow | S6 | inline | pending | |

## Log

L1 (2026-12-05, original request, verbatim): "uiero crear un proyecto enfocado a recursos humanos donde se permitan crear empleados administrarlos organigrama etc deseo hacerlo con tecnologia .net core osea proyecto web poyecto api base de datos postgresql con clean code, quiero hacerlo con sdd entonces primero quiero que me ayudes a crear los requerimientos"

L2 (2026-12-05, verbatim): "la idea es tener todo en docker"; "primero nos vamos a limitar que todo funcione en ambiente local"; "vamos hacer todo con clean code"

L3 (2026-12-05): requirements and design approved. User asked for the delivery 1 specification and tasks.

L4 (2026-12-05): .NET 10 pinned with `global.json`; TDD confirmed ("perfecto trabajar con tdd, vas a crear un agente y skills?"); user agreed ("si") to a project `CLAUDE.md` now and skills later.

L5 (2026-12-05, verbatim): "apruebo la entrega, pero vamos a subir lo que llevamos al repositorio". Delivery 2 also seeds two demo companies (design section 7).

L6 (2026-12-05): user asked to be told when finished to review and compile; approved ("si") a repository `nuget.config` using only nuget.org, because a global private feed broke the build (NU1900).

L7 (2026-12-05): asked about CI/CD ("pero a futuro si deseamos implementar integracion continua y despliegue continuo que deberiamos hacer?"); approved ("si") CI as T6 of this delivery. CD deferred until a hosting target exists.

L9 (2026-12-05): native review of T2 (commit 3433e31) approved. Follow-ups, non-blocking: R3-001 `init-roles.sql` fails if run for a second database in the same cluster (address in T5); R3-002 the company time zone is not validated as an existing zone (address in delivery 2).

L10 (2026-12-05): `/code-review` of the branch before merging; user chose to fix first ("corrige"). Fixed: no DELETE on `companies` for `corehr_app` (initial migration edited, never applied to a persistent database); company identifiers stored in lower case; `.gitignore` covers `.env.*`, key and PEM files; dependency test checks shared build files. Pending: RLS and query filter (T3), rerunnable role script (T5), time zone validation (delivery 2), `/security-review`. Branch not merged.

L11 (2026-12-05): `/security-review` found no high or medium issues; at the user's request ("si integremos a main") T1 and T2 were merged into `main` (dcbf0b4) before T3. L12: user asked for a README ("podemos tambien actualizar el readme").

L14 (2026-12-05): user agreed ("si") to run no separate verification of T2 now; one independent verification covering all of S4 and S5 runs when T3 is finished.

L15 (2026-12-05): T3 uses a new branch, `feature/tenant-isolation`.

L16 (2026-12-05, verbatim): "una rama por cada T (sí, por tarea)". Replaces the one-branch-per-delivery rule: each task is reviewed and merged into `main` on its own.

L17 (2026-12-05): user agreed ("si") to set the tenant when a connection opens instead of per transaction; design section 3 updated.

L18 (2026-12-05): independent verification of S4 and S5 on bc4898f: pass, no blockers; migration down and up checked. Advisories: (1) SQL run as `corehr_app` can change `app.tenant_id`, so SQL injection would defeat isolation; (2) a context given an already open or shared connection keeps its tenant (delivery 2); (3) `companies` has no Row-Level Security (delivery 2, before company endpoints); (4) the `departments` primary key lacks `tenant_id`, so a duplicate id reveals existence; (5) Npgsql `Multiplexing` is incompatible; (6) Row-Level Security is not forced for the owner role.

L19 (2026-12-05): `/security-review` of T3: no high or medium findings. `/code-review`: a failure setting the tenant left the connection open; reproduced (2 tests RED), fixed by closing it, 43 tests pass. Its other two findings are advisories (3) and (4) of L18.

Assumptions accepted with the approval: the S4 columns; `departments` as the table used to prove isolation.
