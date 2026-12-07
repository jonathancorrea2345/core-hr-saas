# Design

## Context

Ver `proposal.md`. La edición de un empleado ya corre en una transacción que bloquea su fila. Mover departamentos evita ciclos con la regla en `Domain` y un bloqueo `FOR UPDATE` de la fila de la empresa. Los empleados nunca se borran.

## Goals / Non-Goals

**Goals:**
- Que dos escrituras simultáneas no puedan formar un ciclo ni pisarse.
- Que el historial se pueda leer aunque cambie la estructura de la empresa.

**Non-Goals:**
- Cambios con vigencia futura, o editar entradas anteriores a la última.
- Elegir al jefe buscándolo por nombre.

## Decisions

- **Jefe en la fila del empleado** (`manager_id`), con clave foránea compuesta `(tenant_id, manager_id)` y restricción `manager_id <> id`. El historial no es la fuente de la situación actual, así que la búsqueda y el organigrama no dependen de fechas.
- **El jefe se indica por correo laboral** en la API (`managerEmail`) y en la web, como lo pedirá la importación CSV (FR-15). Una lista desplegable no sirve con 5.000 empleados.
- **Ciclos**: la regla vive en `Domain`. Crear y editar toman primero el bloqueo de la fila de la empresa y después el del empleado, siempre en ese orden. Serializa las ediciones de una empresa, algo aceptable con pocas personas de RR. HH.; bloquear solo cuando cambia el jefe exigiría leer antes de bloquear.
- **Versión** como columna entera `version` que aumenta en cada cambio. Se prefiere a `xmin` porque es explícita y no depende de un detalle de PostgreSQL.
- **Historial** en `employee_assignments`: empleado, `effective_from` (fecha de calendario, única por empleado), identificadores de cargo, departamento y jefe, y los textos del cargo y de la ruta del departamento. Los identificadores de cargo y departamento no tienen clave foránea, para que el historial no impida eliminarlos; sirven para comparar entradas. Del jefe solo se guarda el identificador y su nombre se lee del empleado: así una anonimización futura lo alcanza.
- **«Hoy»** se calcula con la zona horaria de la empresa (NFR-06).
- **Permisos**: `corehr_app` puede insertar, actualizar y borrar en el historial. El borrado hace falta cuando una corrección deja la última entrada igual a la anterior; la auditoría conserva ambas acciones.

## Risks / Trade-offs

- [Un error en una entrada que ya no es la última no se puede corregir] → aceptado en esta entrega.
- [HR necesita saber el correo del jefe] → se copia desde la lista de empleados.
- [Los datos demo ya cargados no reciben jefes, porque solo se cargan en empresas sin empleados] → en local se recrean con `docker compose down -v`.

## Migration Plan

Una migración agrega `manager_id` y `version`, crea el historial con su política y permisos, e inserta la entrada inicial de cada empleado existente. La API y la web se despliegan juntas, porque la edición empieza a exigir la versión.

## Pantallas revisadas

- Edición `/employees/{id}/edit` con el aviso de datos desactualizados y su enlace, en español y con Compose, a 1920 y 390 px.
- Alta `/employees/new` con jefe y edición con «Jefe actual», a 1920 y 390 px.
- Rechazos de ciclo y de correo de jefe desconocido en la edición, a 390 px.
- Edición con fecha de vigencia e historial de dos entradas, a 1920 px; rechazo de una fecha futura con el historial, a 390 px.
