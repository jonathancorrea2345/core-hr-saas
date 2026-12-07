# Proposal

## Why

La tabla `departments` existe desde la entrega 1, pero nadie puede crear ni mantener departamentos: no hay API ni pantallas. Es la primera parte de la entrega 3 (FR-11); los empleados de la entrega 4 necesitan departamentos donde ubicarse, y el organigrama de la entrega 5 los usa para agrupar.

## What Changes

- HR crea, lista, renombra, mueve y elimina departamentos de su empresa. Ningún otro rol tiene acceso por ahora (Company Admin, Manager y Employee reciben 403).
- Los departamentos forman una jerarquía sin ciclos: mover un departamento bajo sí mismo o bajo uno de sus descendientes se rechaza.
- El nombre es único entre hermanos, es decir, dentro del mismo padre y entre los departamentos raíz, sin distinguir mayúsculas. Lo garantiza un índice único en la base de datos.
- Un departamento con subdepartamentos no se elimina.
- **Fuera de esta entrega:** la regla «no se elimina un departamento con empleados activos» llega en la entrega 4, cuando exista la tabla de empleados; la clave foránea de esa tabla protegerá la base con `Restrict` desde el primer día.
- Un departamento de otra empresa y uno que no existe dan el mismo 404.
- La web ofrece una pantalla de departamentos en árbol, con formularios para crear, renombrar y mover, y una confirmación antes de eliminar.
- No se registra auditoría de estos cambios: NFR-03 no la pide para la estructura organizacional.

## Capabilities

### New Capabilities
- `department-management`: crear, listar, renombrar, mover y eliminar departamentos, la jerarquía sin ciclos, el nombre único entre hermanos, el acceso solo para HR y las pantallas de departamentos.

### Modified Capabilities
- `data-model`: la tabla `departments` rechaza dos departamentos con el mismo nombre bajo el mismo padre.

## Impact

- `Domain`: renombrar y mover un departamento, con la regla de los ciclos. `Application` e `Infrastructure`: el servicio que aplica las reglas, con el nombre único y la comprobación de subdepartamentos. `Api`: endpoints `/departments` y una política nueva para el rol HR. `Contracts`: los tipos de petición y respuesta. `Web`: la pantalla, el menú «Departamentos» para HR, la política de HR y los textos en `Texts.*.resx`.
- Migración de base de datos aditiva: un índice único sobre `departments`. `corehr_app` ya tiene `SELECT`, `INSERT`, `UPDATE` y `DELETE` sobre la tabla y la política de Row-Level Security ya existe, así que no hay permisos nuevos.
- Los datos demo de departamentos llegan con `manage-positions`, junto con los cargos.
