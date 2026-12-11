# Design

## Context

El sistema ya tiene empleados con su baja, historial y anonimización (la fila nunca se borra), la política `Hr` y la de `Employee`, la fecha de «hoy» en la zona horaria de la empresa (`company.Today`), el bloqueo de la fila del empleado al editarlo, darlo de baja o anonimizarlo, y un patrón probado para un módulo de empresa con administración, lectura aislada y auditoría sin contenido (las noticias). No hay activos. Ver proposal.md.

## Goals / Non-Goals

**Goals:**
- Que HR lleve el inventario y las asignaciones, con historial por activo y por empleado, y que cada Employee vea los suyos.
- Que la baja no se bloquee por activos sin devolver, pero que nunca se pierdan de vista.
- Que los activos queden aislados por empresa como cualquier otro dato, sin infraestructura nueva.

**Non-Goals:**
- Valor o depreciación, fotos o documentos, solicitud de activos, mantenimiento y garantías, importación CSV, avisos por correo, vista del Manager.

## Decisions

**1. Dos tablas.** `assets` (`id`, `tenant_id`, `name`, `code`, `type`, `retired_at` nulo, `created_at`, `updated_at`, `version`) y `asset_assignments` (`id`, `tenant_id`, `asset_id`, `employee_id`, `assigned_on` y `returned_on` como fechas de calendario, `created_at`). Ambas con filtro de consulta de EF Core y política de Row-Level Security por `tenant_id`; las claves foráneas a `assets` y `employees` son compuestas con `tenant_id` y sin borrado en cascada (ni un activo ni un empleado se borran, así que el historial no puede quedar huérfano). La migración concede a `corehr_app` solo `SELECT`, `INSERT` y `UPDATE`: no hay `DELETE` porque nada se borra.

**2. El estado se deriva, no se guarda.** Retirado es `retired_at` no nulo; asignado es tener una asignación con `returned_on` nulo; lo demás es disponible. Guardar el estado aparte permitiría que contradijera las asignaciones. Dos garantías en la base, además de las reglas del dominio: un índice único parcial sobre `asset_assignments (asset_id) WHERE returned_on IS NULL` (como máximo una asignación abierta) y una restricción `returned_on >= assigned_on`.

**3. Código único sin distinguir mayúsculas.** Índice único sobre `(tenant_id, lower(code))`; el 409 sale de interceptar esa violación, y el dominio valida el resto (longitudes, tipo de la lista, sin caracteres de control). El tipo se guarda como texto con una restricción `CHECK` sobre la lista fija, como los motivos de baja.

**4. Las reglas viven en el dominio.** `Asset` valida y edita (`Create`, `Edit`, `Retire`), y `AssetAssignment` aplica las reglas de fechas (`Assign` y `Return`): no futuras, entrega no anterior al ingreso del empleado ni a la devolución anterior del activo, devolución no anterior a la entrega. La infraestructura carga los datos, toma los bloqueos y guarda, como en `EmployeeAdministration`. La fecha de «hoy» sale de la zona horaria de la empresa.

**5. Bloqueos.** Asignar toma, en este orden, la fila del activo (`FOR UPDATE`) y la del empleado (`FOR SHARE`): el primero serializa dos asignaciones del mismo activo (el índice único es la última defensa) y el segundo hace que una baja simultánea espere a que la asignación termine, o que la asignación vea la baja ya registrada y responda 409. Devolver y retirar bloquean solo la fila del activo. Dar de baja no cambia: sigue bloqueando solo al empleado, y no toca las asignaciones.

**6. Versión del activo.** `GET /assets/{id}` entrega la versión y editar y asignar la exigen (409 si cambió); editar, asignar, devolver y retirar la incrementan. Así una pantalla vieja que cree que el activo sigue disponible no pisa lo que otra persona de HR acaba de hacer. Devolver y retirar no la exigen: HR registra un hecho que ya ocurrió o una decisión que solo vale si el activo no está asignado, y ambos se comprueban bajo el bloqueo (409 si no se cumple).

**7. Quién hace qué.** Todo el inventario y las asignaciones usan la política `Hr`; `GET /me/assets` usa la de `Employee` y toma a la persona de la cuenta, nunca de la petición. Un activo o un empleado de otra empresa responde 404 por el filtro y la política. Rutas: `GET|POST /assets`, `GET|PUT /assets/{id}`, `POST /assets/{id}/retirement`, `POST /assets/{id}/assignments`, `POST /assets/{id}/return`, `GET /employees/{id}/assets` y `GET /me/assets`. La asignación identifica al empleado por su correo laboral (`employeeEmail`), como el jefe en el formulario de empleados: un correo que no existe da 400 con el campo, y uno de quien ya se fue, 409. Las listas van en páginas de 20.

**8. La baja y la anonimización no cambian.** La baja no mira los activos (la regla de FR-09 es solo informativa): sus asignaciones abiertas siguen abiertas, el empleado sigue apareciendo en ellas y la ficha las muestra. Anonimizar conserva la fila, así que el historial sigue válido y muestra el nombre anonimizado. Asignar a quien ya se fue se rechaza; devolver sí se permite. Los activos no entran en la exportación de datos personales ni en la anonimización (supuesto de la propuesta); si se decide lo contrario, `PersonalDataReader` es el único lugar a tocar.

**9. Auditoría sin contenido.** Cinco acciones nuevas (`asset.created`, `asset.edited`, `asset.retired`, `asset.assigned`, `asset.returned`) con la cuenta, el momento y el activo en `SubjectId`; la asignación y la devolución guardan además al empleado. Nunca nombre ni código. Una operación rechazada o que no cambia nada no registra, y el registro se escribe en la misma transacción.

**10. Pantallas.** `/assets` (lista con filtros por estado y tipo, solo HR), `/assets/new` y `/assets/{id}/edit` (formulario plano de servidor que conserva lo escrito), `/assets/{id}` (detalle con historial y los formularios de asignar y devolver) y `/assets/{id}/retire` (confirmación). En la ficha del empleado, una sección «Activos» solo para HR, con los asignados y los devueltos. `/my-assets` («Mis activos») para el Employee, solo lectura. Enlace «Activos» en el menú de HR y «Mis activos» en el del Employee; ninguna otra cuenta ve esas rutas ni esos enlaces. Sin JavaScript, en español e inglés, y a 390 px sin desbordar.

**11. Datos demo.** El cargador pasa a crear, después de los empleados y en una empresa sin activos, entre 8 y 12 activos con tipos mezclados, la mitad o más asignados a empleados demo, uno disponible y uno con una asignación ya devuelta, y solo si la empresa no tiene ninguno, bajo el mismo bloqueo de la empresa que los empleados y las noticias. Las fechas de entrega son anteriores a hoy y no anteriores al ingreso del empleado. Nombres y códigos son ficticios y en el idioma de la empresa.

## Risks / Trade-offs

- Un activo asignado a quien ya se fue queda «asignado» hasta que HR registre la devolución: es lo deseado (el activo sigue sin estar en la empresa), pero la lista de «sin devolver tras la baja» depende de que HR mire la ficha. No hay aviso ni reporte, queda fuera del MVP.
- Sin `DELETE` para `corehr_app`, un activo creado por error solo se puede retirar, no borrar: aceptable, y deja el código ocupado (el índice cuenta los retirados).
- Asignar por correo laboral es cómodo y repite un patrón existente, pero depende de que HR lo escriba bien; un error da 400 con el campo y no asigna a quien no es.
- La asignación y la baja simultáneas se resuelven con bloqueos de fila, no con una restricción: se cubre con una prueba de concurrencia contra PostgreSQL real.
- Los activos no se incluyen en la exportación de privacidad. Si una auditoría exige saber qué tuvo una persona, el historial lo tiene HR, no la persona que descarga sus datos.
