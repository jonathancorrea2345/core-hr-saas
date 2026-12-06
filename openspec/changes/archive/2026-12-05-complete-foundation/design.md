# Diseño

## Context

La solución, el esquema y el aislamiento ya existen. El diseño general está en `docs/design.md`.

## Goals / Non-Goals

**Goals:**
- Que el sistema funcione completo en local.

**Non-Goals:**
- Despliegue, autenticación y funcionalidades de negocio.

## Decisions

- Cada tarea (T4, T5, T6) se hace en su propia rama, se revisa y se integra a `main` por separado.
- La web usa MudBlazor y consume la API; solo referencia `Contracts`.
- La integración continua toma la versión del SDK de `global.json`.

## Risks / Trade-offs

- `deploy/db/init-roles.sql` falla si se ejecuta para una segunda base del mismo clúster → resolverlo en T5.
