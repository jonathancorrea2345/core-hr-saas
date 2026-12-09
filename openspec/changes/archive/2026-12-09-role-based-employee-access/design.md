# Design

## Context

Hoy la API de empleados es un solo grupo `/employees` con la política `Hr` y las cuentas (`accounts`, Identity) no conocen al empleado que representan: la cuenta tiene correo y rol, el empleado tiene correo laboral, y nada los une. Los empleados ya tienen versión, jefe (`manager_id`), estado activo o de baja y auditoría. Ver proposal.md para la motivación.

## Goals / Non-Goals

**Goals:**
- Que el Manager vea el equipo y el Employee su perfil, con el mínimo de datos y sin tocar las rutas de HR.
- Que el aislamiento entre empresas y el acceso por rol queden probados, no supuestos.

**Non-Goals:**
- Privacidad (NFR-04), organigrama, importación CSV.
- Que el Manager edite, o vea historiales y bajas.
- Roles nuevos o permisos configurables (los roles son fijos).

## Decisions

**1. Vínculo guardado en la cuenta (`accounts.employee_id`).** Una columna anulable, única cuando no es nula, con clave foránea compuesta `(tenant_id, employee_id)` como la del jefe, para que la base rechace un empleado de otra empresa. Se llena al invitar si ya existe un empleado con ese correo laboral, y al crear un empleado si ya existe una cuenta sin vínculo con ese correo (comparación sin distinguir mayúsculas, dentro de la empresa). Alternativa descartada: unir por correo en cada petición. Un cambio de correo de HR movería o rompería el acceso, y permitiría que HR asigne a una cuenta el perfil de otra persona sin dejar rastro.

**2. Rutas nuevas, las de HR intactas.** `/team` y `/team/{id}` para el Manager, `/me` (GET y PUT) para el Employee, cada una con su política de rol. Así `/employees` sigue exigiendo HR y devuelve 403 a los demás sin condicionales nuevos. Alternativa descartada: abrir `/employees` a los tres roles y filtrar por rol dentro: cada endpoint existente tendría que recordar qué campos y qué filas corresponden, y un olvido filtraría datos.

**3. Respuestas distintas por vista.** `TeamMemberResponse` solo declara los campos laborales; no hay forma de que un campo personal viaje por omisión.

**4. Equipo recorrido en memoria.** Se leen el identificador y el jefe de los empleados activos de la empresa, se recorre la jerarquía desde el empleado vinculado (más él mismo) y se consultan los miembros por sus identificadores, dentro de la empresa por el filtro y la política de filas. Una consulta recursiva en SQL tardaba unos 600 ms con 5.000 empleados contra unos 80 ms de este recorrido. Los ciclos ya no existen por `reporting-lines`. Pedir un empleado fuera de ese conjunto da 404.

**5. Edición de contacto con el patrón actual.** Un método propio en `EmployeeAdministration` que toma el bloqueo de la fila, valida la versión y los formatos de teléfono y correo personal como HR, cambia solo esos tres campos, sube la versión y audita con el mismo registro de cambios. La petición tiene solo esos tres campos y la versión, así que los demás se ignoran. Quien dejó la empresa recibe el 409 de «ya se fue».

**6. Quién es «yo» sale de la base, no del token.** La cuenta se revalida en cada petición; el empleado vinculado se lee de `accounts` en cada petición, para que un vínculo nuevo o una baja surtan efecto sin cerrar la sesión.

**7. Web.** `/team` y `/me`, con las políticas `Manager` y `Employee` en la web y el menú por rol. Pantallas de formulario como las de empleados: rechazo con motivo y lo escrito conservado, sin datos personales en la dirección.

## Risks / Trade-offs

- Un correo mal escrito al invitar deja la cuenta sin vínculo y sin acceso; no hay herramienta para vincular a mano en este cambio.
- La empresa solo puede vincular al crear o invitar: una cuenta e invitación previas a este cambio quedan sin vínculo hasta que se repita la coincidencia (se puede resolver por una migración de datos si se necesita).
- Un Manager dado de baja conserva su cuenta (la desactiva el Company Admin) y verá un equipo vacío.
- La consulta recursiva debe cumplir 2 segundos con 5.000 empleados; se mide en una prueba de integración.
