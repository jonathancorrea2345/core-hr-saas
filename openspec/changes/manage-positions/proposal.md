# Proposal

## Why

Los cargos son la segunda parte de la entrega 3 (FR-12): los empleados de la entrega 4 necesitan un cargo obligatorio y el catálogo de cargos todavía no existe, ni la tabla ni la API ni las pantallas. Este cambio también carga los datos demo de departamentos y cargos que `manage-departments` dejó pendientes.

## What Changes

- Nueva tabla `positions` por empresa, con `tenant_id`, filtro de consulta de EF Core y política de Row-Level Security.
- HR crea, lista, renombra y elimina cargos de su empresa. Es una lista plana: un cargo solo tiene nombre, sin jerarquía. Ningún otro rol tiene acceso (Company Admin, Manager y Employee reciben 403).
- El nombre es obligatorio, sin espacios sobrantes en los extremos, de hasta 100 caracteres y único por empresa sin distinguir mayúsculas; lo garantiza un índice único en la base de datos.
- Un cargo de otra empresa y uno que no existe dan el mismo 404.
- La web ofrece `/positions` (solo HR, entrada «Cargos» del menú) con la lista y formularios para crear y renombrar, y una confirmación antes de eliminar.
- Los datos demo cargan departamentos y cargos para cada empresa ficticia, de forma repetible.
- **Fuera de esta entrega:** la regla «no se elimina un cargo en uso» llega en la entrega 4, cuando exista la tabla de empleados; su clave foránea protegerá la base con `Restrict` desde el primer día. No hay auditoría de estos cambios, igual que en departamentos.

## Capabilities

### New Capabilities
- `position-management`: crear, listar, renombrar y eliminar cargos, el nombre único por empresa, el acceso solo para HR y la pantalla de cargos.

### Modified Capabilities
- `data-model`: nueva tabla `positions` con aislamiento por empresa y nombre único.
- `department-management`: el nombre rechaza caracteres de control y se guarda en forma Unicode compuesta, igual que en cargos (hallazgo de la revisión de T27).
- `demo-data`: la carga incluye departamentos y cargos de cada empresa ficticia.

## Impact

- `Domain`: la entidad `Position` con su validación de nombre. `Infrastructure`: el servicio que aplica las reglas, la configuración de EF Core y el sembrado demo. `Api`: endpoints `/positions` con la política `Hr` que ya existe. `Contracts`: tipos de petición, respuesta y títulos de problema. `Web`: la pantalla, el menú, los textos en `Texts.*.resx` y las pruebas.
- Migración de base de datos nueva: tabla `positions`, índice único, política de RLS y concesión de `SELECT`, `INSERT`, `UPDATE` y `DELETE` a `corehr_app`.
- Cada pantalla nueva se revisa en un navegador a 1920 y 390 px, y se anotan las pantallas revisadas.
