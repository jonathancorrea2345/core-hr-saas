# Design

## Context

Ver `proposal.md` para el motivo. Este cambio repite el patrón de `manage-departments`, más simple porque no hay jerarquía:

- `departments` y su servicio `DepartmentAdministration` son el modelo: política `Hr` en la API y la web, conflictos que viajan en el título del problema con constantes en `Contracts`, bloqueo `FOR UPDATE` de la fila de la empresa cuando una regla depende de varias filas.
- El aspecto de las pantallas sigue `web-appearance`: tarjeta estrecha para formularios, `wide-card` para tablas, `data-table` con `data-label` y `role`, botón `danger` en confirmaciones irreversibles.

## Goals / Non-Goals

**Goals:**
- Que HR mantenga el catálogo de cargos de su empresa por la API y la web.
- Que el nombre no se repita en la empresa, también ante peticiones simultáneas.

**Non-Goals:**
- La regla de «no eliminar un cargo en uso»: llega en la entrega 4 con los empleados.
- Jerarquía, niveles, descripción o cualquier otro dato del cargo.

## Decisions

- **Lista plana, solo nombre.** Es lo que pide FR-12 y lo que necesitan los empleados; lo demás se agrega cuando haya una necesidad real.
- **Índice único `ix_positions_name` sobre `(tenant_id, lower(name))`.** Sin `COALESCE`, porque no hay padre nulo. Solo esa violación se lee como «nombre repetido» (409), como en departamentos.
- **Renombrar con `PUT /positions/{id}` (204)**, crear con `POST /positions` (201), listar con `GET /positions` y eliminar con `DELETE /positions/{id}` (204). Un cargo ajeno o inexistente da 404.
- **Eliminar no toma el bloqueo de la empresa:** no hay regla que dependa de varias filas hasta la entrega 4; la clave foránea de empleados protegerá la base.
- **Datos demo:** el sembrado carga departamentos y cargos con nombres ficticios en cada empresa, buscando por nombre para no duplicar al repetirse.
- **Pantalla `/positions`:** tabla `wide-card` con un formulario por fila para renombrar y «Eliminar» que lleva a una confirmación con botón `danger`, igual que departamentos.

## Risks / Trade-offs

- La lista no está paginada: aceptable con el volumen del MVP.
- Los avisos de la pantalla viajan en parámetros de la dirección, el mismo patrón de `/users` y `/departments`.
- `lower(name)` sigue la collación de PostgreSQL para caracteres no ASCII.
