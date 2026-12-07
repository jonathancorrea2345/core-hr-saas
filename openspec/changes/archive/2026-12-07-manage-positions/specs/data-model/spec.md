# data-model Specification

## ADDED Requirements

### Requirement: Cargos por empresa
La tabla `positions` SHALL guardar los cargos de una empresa con `id`, `tenant_id`, `name` y `created_at`, con filtro de consulta de EF Core y política de Row-Level Security por `tenant_id`. La base de datos MUST rechazar dos cargos de la misma empresa con el mismo nombre, sin distinguir mayúsculas, con un índice único sobre `(tenant_id, lower(name))`. `corehr_app` SHALL tener solo `SELECT`, `INSERT`, `UPDATE` y `DELETE` sobre la tabla.

#### Scenario: Nombre repetido con otras mayúsculas
- **WHEN** se inserta un cargo cuyo nombre solo difiere en mayúsculas de otro de la misma empresa
- **THEN** la base rechaza la inserción

#### Scenario: Mismo nombre en otra empresa
- **WHEN** se inserta un cargo con el nombre de un cargo de otra empresa
- **THEN** la base lo acepta

#### Scenario: Aislamiento
- **WHEN** una consulta se ejecuta con la empresa de un usuario
- **THEN** solo ve los cargos de esa empresa
