# Historial: entrega 1 (T1 a T3)

Registro anterior a OpenSpec. Las especificaciones vigentes están en `openspec/`. El documento original completo, en inglés, está en el historial de git (`odd/tasks/solution-foundation.md`).

## Tareas terminadas

| Tarea | Resultado |
|---|---|
| T1 | Solución, proyectos, calidad compartida y prueba de dependencias |
| T2 | Entidades, mapeo, migraciones y roles de base de datos |
| T3 | Empresa en el contexto, filtros de consulta, Row-Level Security y pruebas de aislamiento (43 pruebas) |

## Decisiones

- .NET 10 fijado con `global.json`; desarrollo con TDD.
- `nuget.config` usa solo nuget.org, porque un origen privado global rompía la compilación.
- Una rama por cada tarea, revisada e integrada a `main` por separado.
- La empresa se establece al abrir la conexión, no por transacción.

## Pendientes conocidos

- La zona horaria de la empresa no se valida (entrega 2).
- `companies` no tiene Row-Level Security (entrega 2, antes de crear endpoints de empresas).
- Un contexto que recibe una conexión ya abierta conserva su empresa (entrega 2).
- SQL ejecutado como `corehr_app` puede cambiar `app.tenant_id`: una inyección SQL anularía el aislamiento.
- La clave primaria de `departments` no incluye `tenant_id`, así que un id duplicado revela que existe.
- Npgsql `Multiplexing` es incompatible con este enfoque.
- Row-Level Security no está forzada para el rol dueño.
- `init-roles.sql` no se puede repetir para una segunda base (T5).
