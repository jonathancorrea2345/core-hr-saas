# Design

## Context

Ver `proposal.md` para el motivo. Cuatro hechos del código condicionan este cambio:

- `departments` existe desde la entrega 1 con `id`, `tenant_id`, `name`, `parent_id`, `created_at`, Row-Level Security y una clave foránea compuesta `(tenant_id, parent_id)` que impide un padre de otra empresa. `corehr_app` ya tiene `SELECT`, `INSERT`, `UPDATE` y `DELETE` sobre la tabla, y la entidad `Department` solo sabe crearse.
- Solo hay políticas `PlatformAdmin` y `CompanyAdmin`, tanto en la API como en la web; no existe una política para el rol HR.
- Los servicios de administración (`UserAdministration`) viven en `Infrastructure`, se registran con una extensión `AddX` y bloquean la fila de la empresa con `SELECT * FROM companies FOR UPDATE` dentro de una transacción cuando una regla depende de varias filas.
- Los conflictos que la web debe distinguir (como «último Company Admin») viajan en el título del problema, con constantes compartidas en `Contracts` (`UserProblem`).

## Goals / Non-Goals

**Goals:**
- Que HR mantenga la jerarquía de departamentos de su empresa por la API y la web.
- Que la jerarquía no tenga ciclos y los nombres no se repitan entre hermanos, también ante peticiones simultáneas.

**Non-Goals:**
- La regla de «no eliminar un departamento con empleados activos»: llega en la entrega 4 con la tabla de empleados.
- Cargos y datos demo (`manage-positions`).
- Auditoría de estos cambios, orden manual de los hermanos, jerarquía de profundidad limitada, y acceso de otros roles a la lectura.

## Decisions

**1. La regla de ciclos vive en `Domain`.** `Department` gana `Rename(name)` y `MoveTo(parentId, parentOf)`, que lanza si habría un ciclo para que el propio dominio proteja la regla, y una función pura `DepartmentHierarchy.WouldCreateCycle(departmentId, newParentId, parentOf)` recorre los ancestros del nuevo padre por una consulta `parentOf(id)` y devuelve verdadero si llega al propio departamento. Es pura, así que se prueba en `Domain.Tests` sin base de datos. La validación del nombre (obligatorio, sin espacios en los extremos, hasta 100 caracteres) también es de `Domain`, y `Create` la reutiliza.

**2. Un servicio, `DepartmentAdministration`, en `Infrastructure`.** Métodos `CreateAsync`, `ListAsync`, `UpdateAsync(id, name, parentId)` y `DeleteAsync(id)`, con la empresa tomada de `MutableTenantContext`. Se registra con `AddDepartmentAdministration()` como las demás. No se añade ninguna abstracción nueva: las reglas de negocio quedan en `Domain` y el servicio solo coordina.

**3. Mover y eliminar bajo el bloqueo de la empresa.** `UpdateAsync` y `DeleteAsync` abren una transacción y bloquean la fila de la empresa con `SELECT * FROM companies FOR UPDATE`, igual que `UserAdministration`. Así dos movimientos simultáneos (A bajo B y B bajo A) se serializan y el segundo ve el ciclo. Antes de comprobar el ciclo, el servicio carga los pares `(id, parent_id)` de la empresa en memoria (la tabla filtra por empresa) y se los pasa a `DepartmentHierarchy`. Crear no necesita el bloqueo: un departamento nuevo no puede cerrar un ciclo.

**4. El nombre único lo garantiza un índice, no una consulta.** Una migración aditiva crea `ix_departments_sibling_name` como índice único sobre `(tenant_id, COALESCE(parent_id, '00000000-0000-0000-0000-000000000000'), lower(name))`; `COALESCE` es necesario porque en PostgreSQL dos `NULL` nunca chocan en un índice único y los departamentos raíz quedarían sin protección. EF Core no modela índices con expresiones, así que se crea con `migrationBuilder.Sql` y no cambia la instantánea del modelo. El servicio traduce la violación `23505` a conflicto, como `UserInvitations` con el correo.

**5. Eliminar: comprobar y dejar que la base proteja.** `DeleteAsync` cuenta los hijos del departamento y responde conflicto si hay alguno; la clave foránea con `Restrict` es la red de seguridad si un hijo se crea entre la comprobación y el borrado (aquí el bloqueo de la empresa no lo cubre, porque crear no lo toma), y el servicio traduce la violación `23503` al mismo conflicto. Cuando exista `employees`, su clave foránea con `Restrict` ya protegerá al departamento con empleados.

**6. Endpoints bajo `/departments` con una política nueva `Hr`.** `POST /departments` (`{ name, parentId }`, 201 con el departamento), `GET /departments` (lista plana con `id`, `name`, `parentId`; la web arma el árbol), `PUT /departments/{id}` (`{ name, parentId }`, 204; los mismos valores dan 204 sin cambios) y `DELETE /departments/{id}` (204). La política `Hr` se añade en la API y en la web con `RequireRole("Hr")`, junto a las existentes. Respuestas: 400 para nombre inválido o padre inexistente o de otra empresa (mismo mensaje), 404 para un departamento ajeno o inexistente (mismo contenido), 409 para nombre repetido, ciclo o subdepartamentos. La respuesta 201 no lleva cabecera `Location`, porque no hay `GET /departments/{id}` (el mismo hueco conocido de `POST /companies`).

**7. Contratos y títulos de conflicto.** `Contracts/Departments` con `DepartmentRequest(Name, ParentId)`, `DepartmentResponse(Id, Name, ParentId)` y `DepartmentProblem` con tres constantes de título (nombre repetido, ciclo, con subdepartamentos), para que la web muestre el motivo exacto sin comparar texto libre.

**8. Web: una página `/departments` con formularios HTML.** Páginas de SSR estática con `[ExcludeFromInteractiveRouting]` y formularios con antiforgery, como `/users`: el árbol se pinta con un fragmento recursivo; cada departamento tiene un formulario con su nombre y un selector de padre (sin él mismo ni sus descendientes, que es solo ayuda: la API es la que decide) y un enlace «Eliminar» que lleva a `GET /departments/{id}/delete`, una confirmación con el nombre y su botón; solo el `POST` elimina. Endpoints web `POST /departments`, `POST /departments/{id}` y `POST /departments/{id}/delete`, con la política `Hr`. El menú «Departamentos» solo aparece para HR. Un rechazo vuelve a `/departments?error=<motivo>`; la API caída da `unavailable`; la sesión rechazada lleva a `/session-ended`.

**9. Pruebas.** `Domain.Tests`: ciclo (a sí mismo, a un descendiente, a un hermano, a la raíz), nombre inválido y renombrar. API con PostgreSQL real: crear (raíz, subdepartamento, nombre inválido, padre ajeno o inexistente), nombre único (hermano con otras mayúsculas, raíz, mismo nombre bajo otro padre, dos creaciones simultáneas), mover (a otro padre, a la raíz, ciclo, movimientos simultáneos, sin cambios), eliminar (hoja, con hijos), aislamiento (ajeno e inexistente con el mismo 404, la lista solo trae la empresa propia), otros roles y sin sesión, y el índice único directo en la base. Web con la API simulada: árbol, crear, renombrar y mover, confirmación de eliminar, cada rechazo, API caída, otros roles, textos en español.

## Risks / Trade-offs

- **Eliminar con empleados no se comprueba todavía** → hasta la entrega 4 no hay empleados, así que no hay nada que proteger; la clave foránea de `employees` lo hará sin tocar esta regla.
- **El bloqueo de la empresa serializa mover y eliminar** → es raro y breve, y es el mismo costo que ya pagan los cambios de usuarios.
- **Cargar todos los departamentos de la empresa para ver el ciclo** → una empresa tiene cientos como mucho en este MVP; si crece se cambia por una consulta recursiva sin cambiar el contrato.
- **Crear un hijo mientras se elimina el padre** → el bloqueo no lo cubre, pero la clave foránea `Restrict` lo rechaza y el servicio lo devuelve como conflicto.
- **`lower(name)` depende de la configuración de la base** → para nombres con caracteres no ASCII el comportamiento sigue la collación de PostgreSQL; se acepta en el MVP.
- **La lista no está paginada** → se acepta por el tamaño esperado.

## Migration Plan

Una migración aditiva con `CREATE UNIQUE INDEX` sobre `departments`; se aplica con el migrador al desplegar, antes de la API nueva. Falla si ya hay hermanos repetidos, pero hoy no hay ningún departamento (la tabla no tiene datos demo ni API que los cree). Para volver atrás se revierte el cambio y se elimina el índice.
