# Core HR SaaS

Sistema de RR. HH. multiempresa. Es un MVP. Leer `docs/requirements.md` y `docs/design.md`.

## Especificaciones

- Se usa OpenSpec: `openspec/specs/` describe lo construido y `openspec/changes/` lo pendiente.
- No se usan los documentos `odd/tasks/`; el historial anterior está en `docs/history/`.
- Comandos: `npm install` y luego `npx openspec list` o `npx openspec validate --all`.

## Capas

- `Domain` no depende de nada. `Application` depende de `Domain`. `Infrastructure` depende de `Application`.
- `Api` compone `Application`, `Infrastructure` y `Contracts`. `Web` solo referencia `Contracts` y consume la API.
- `Domain`, `Application` y `Contracts` no tienen referencias a paquetes.
- `ProjectDependencyTests` verifica estas reglas.

## Reglas

- TDD: primero la prueba que falla, luego el código y después la refactorización.
- Las reglas de negocio viven en `Domain` y `Application`.
- La empresa proviene del usuario autenticado, nunca de un parámetro de la petición. Toda tabla de empresa tiene `tenant_id`, un filtro de consulta de EF Core y una política de Row-Level Security.
- No probar la persistencia con el proveedor en memoria de EF Core; usar PostgreSQL real.
- Agregar abstracciones solo cuando haya una necesidad real.
- Toda pantalla o formulario nuevo o modificado se revisa en un navegador real, con la aplicación en Compose, en escritorio (1920 px) y en pantalla estrecha (390 px), antes de darlo por terminado. Las pruebas del HTML no ven el aspecto. Se anotan las pantallas revisadas.
- La documentación se escribe siempre en español. El código, los identificadores y los mensajes de commit, en inglés. En OpenSpec, los encabezados estructurales y `SHALL`/`MUST` quedan en inglés.

## Revisiones

- No usar las revisiones ni los comandos de revisión de gentle-ai en este repositorio.
- Cada tarea va en su propia rama. Ejecutar `/code-review` antes de integrarla a `main`.
- Ejecutar además `/security-review` cuando el cambio toque aislamiento entre empresas, autenticación, autorización o permisos de base de datos.

## Comandos

```bash
dotnet build
dotnet test          # las pruebas de integración necesitan Docker
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project src/CoreHr.Infrastructure --output-dir Persistence/Migrations
```

Abrir la solución con Visual Studio 2026; Visual Studio 2022 no admite .NET 10.

## Base de datos

- `deploy/db/init-roles.sql` crea `corehr_migrator` (dueño del esquema) y `corehr_app` (usado por la API).
- Cada migración que agrega una tabla concede a `corehr_app` solo el acceso a datos que necesita.
