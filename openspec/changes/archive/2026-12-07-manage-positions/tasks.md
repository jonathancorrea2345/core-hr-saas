# Tasks

Cada grupo va en su propia rama, con `/code-review` antes de integrarlo a `main`. `/security-review` se ejecuta también en el grupo 1, porque añade una tabla con aislamiento por empresa y permisos de base de datos.

## 1. T27: cargos en la API

- [x] 1.1 `Domain`: entidad `Position` con `Rename` y la validación del nombre (obligatorio, sin espacios en los extremos, hasta 100 caracteres); pruebas unitarias del nombre.
- [x] 1.2 Migración de `positions` con `tenant_id`, filtro de EF Core, política de Row-Level Security, concesiones a `corehr_app` y el índice único `ix_positions_name` sobre `(tenant_id, lower(name))`; pruebas directas en la base: nombre repetido con otras mayúsculas, mismo nombre en otra empresa y aislamiento entre empresas.
- [x] 1.3 Servicio `PositionAdministration` y endpoints `POST|GET /positions`, `PUT|DELETE /positions/{id}` con la política `Hr` y los títulos de conflicto en `Contracts`; pruebas de crear, nombre único (incluidas dos creaciones simultáneas), renombrar, eliminar, cargo ajeno e inexistente con el mismo 404, otros roles y sin sesión.
- [x] 1.4 Hallazgos de la revisión: el nombre de cargos y departamentos rechaza caracteres de control y se guarda en forma Unicode compuesta (NFC); pruebas de dominio y de la API.

## 2. T28: pantallas, datos demo y cierre

- [x] 2.1 Página `/positions` solo para HR, con la lista, formularios de crear y renombrar, confirmación de eliminar con botón `danger`, entrada «Cargos» en el menú y textos en español e inglés; pruebas de cada rechazo, API caída, otros roles y textos en español; revisión en el navegador a 1920 y 390 px.
- [x] 2.2 Datos demo de departamentos y cargos por empresa, repetibles; pruebas de la carga y de que repetirla no duplica.
- [x] 2.3 Recorrido completo contra la API real con Docker Compose, README, `docs/design.md` con los riesgos aceptados y las pantallas revisadas, sincronizar las especificaciones y archivar el cambio.
