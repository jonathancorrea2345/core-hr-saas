# Design

## Context

Ver `proposal.md` para el motivo. `invite-users` dejó la lista `/users` y la política `CompanyAdmin`. Tres hechos del código condicionan este cambio:

- La política `CompanyAdmin` lee el rol del **token** (`RequireRole`), no de la base de datos; el middleware de revalidación lee el rol de la cuenta pero solo compara el sello de seguridad. Cambiar el rol en la base de datos no surte efecto hasta que el token venza, salvo que el sello cambie.
- El sello de seguridad ya cierra las sesiones: el token lleva el sello y el middleware lo compara en cada petición. Los enlaces de invitación y de recuperación también van ligados al sello.
- El bloqueo temporal de Identity lo levanta «olvidé mi contraseña», así que no sirve para desactivar. `corehr_app` ya tiene `SELECT, INSERT, UPDATE` sobre `accounts`; la edición de la configuración de la empresa ya bloquea la fila de la empresa con `FOR UPDATE` dentro de una transacción.

## Goals / Non-Goals

**Goals:**
- Cambiar el rol de una cuenta de la empresa con efecto inmediato sobre sus sesiones.
- Desactivar una cuenta de forma definitiva y cerrar todas sus vías de entrada.
- Garantizar siempre al menos un Company Admin activo, también ante peticiones simultáneas.

**Non-Goals:**
- Reactivar una cuenta desactivada y liberar su correo (decisión explícita del MVP).
- Cancelar una invitación sin desactivar la cuenta, borrar cuentas, o cambiar el correo de una cuenta.
- Roles personalizados o permisos más finos que los cinco roles actuales.
- Límites de peticiones.

## Decisions

**1. Una columna `deactivated_at` en `accounts`.** Nula mientras la cuenta no se desactiva; `Account.Deactivate(at)` la fija y rechaza una segunda vez. Migración aditiva con una columna nula, sin permisos nuevos. La cuenta sigue en la tabla, así que el correo sigue ocupado por el índice único. *Alternativa descartada:* usar el bloqueo de Identity hasta `DateTimeOffset.MaxValue`, porque restablecer la contraseña lo levanta y la persona se reactivaría sola.

**2. Rotar el sello al cambiar el rol o desactivar, solo si la cuenta tiene contraseña.** Cuando la cuenta tiene contraseña, `UpdateSecurityStampAsync` cierra sus sesiones: el rol viejo del token no sobrevive y la web, al recibir 401, termina la sesión. Si la cuenta está pendiente no tiene sesiones, y rotar el sello gastaría los enlaces de su invitación; por eso en ese caso el sello no se toca al cambiar el rol. Al desactivar una cuenta pendiente el sello sí se rota, porque el enlace debe dejar de servir (y además `AcceptAsync` rechaza las desactivadas, así que la defensa es doble).

**3. La desactivación se comprueba en cada puerta, no solo en el sello.** El middleware incluye `DeactivatedAt` en su consulta y rechaza con 401; `SignInService` la trata como cualquier credencial incorrecta (después de verificar la contraseña, para que el tiempo no la delate); `PasswordRecovery.RequestAsync` no envía correo; `ResetAsync` y `AcceptAsync` responden enlace no válido; `ResendAsync` responde conflicto. Con el sello rotado casi todo ya se rechazaría, pero comprobar la columna evita depender de un efecto lateral.

**4. Un servicio, `UserAdministration`, con el bloqueo de la empresa.** `ChangeRoleAsync(id, role, actor)` y `DeactivateAsync(id, actor)` abren una transacción, bloquean la fila de la empresa con `SELECT * FROM companies FOR UPDATE` (como la edición de la configuración), leen la cuenta por consulta (`context.Accounts`, para que apliquen el filtro de EF Core y Row-Level Security, no `FindByIdAsync`), validan, cambian, auditan y guardan juntos. Dos peticiones simultáneas sobre la misma empresa se ejecutan una detrás de otra, y la segunda ve el resultado de la primera.

**5. La regla del último Company Admin.** Antes de quitar el rol `CompanyAdmin` a una cuenta o desactivarla, el servicio cuenta las demás cuentas de la empresa con rol `CompanyAdmin`, contraseña y sin desactivar; si no queda ninguna, responde conflicto sin cambiar nada. Aplica también a quien actúa sobre sí mismo. Una cuenta pendiente no cuenta, porque no puede actuar. La comprobación ocurre bajo el bloqueo de la decisión 4.

**6. Endpoints bajo `/users` con la política `CompanyAdmin`.** `PUT /users/{id}/role` (`{ role }`, 204; el mismo rol responde 204 sin efectos) y `POST /users/{id}/deactivation` (204). Respuestas: 400 para un rol no válido (los mismos cuatro roles de empresa que al invitar), 404 igual para una cuenta ajena o inexistente, 409 para una cuenta ya desactivada y para el último Company Admin activo (con títulos distintos, porque el administrador necesita saber cuál es el motivo). `GET /users` suma el estado `Deactivated`, que prevalece sobre `Pending` y `Active`.

**7. Auditoría.** `account.role_changed` con `Field` = id de la cuenta, `OldValue` y `NewValue` = rol anterior y nuevo; `account.deactivated` con `Field` = id de la cuenta. Ninguna lleva el correo, como `account.invited`. Se guardan en la misma transacción que el cambio.

**8. Web: acciones en la lista y confirmación.** En `/users` cada cuenta no desactivada ofrece un selector de rol con su botón (formulario HTML con antiforgery, `POST /users/{id}/role`) y «Desactivar», que lleva a `GET /users/{id}/deactivate`, una página de confirmación que busca la cuenta en la lista de la API, muestra su correo y el aviso de que no se puede deshacer, y confirma con `POST /users/{id}/deactivate`. Los estados de la API se traducen como en el resto: éxito vuelve a `/users` con un aviso, 404 y 409 con su mensaje, y 401 termina la sesión. Si la cuenta que cambia o se desactiva es la propia, la siguiente petición da 401 y la web lleva a iniciar sesión; no se hace nada especial.

**9. Pruebas.** API con PostgreSQL real: cambio de rol (los cuatro roles, no permitido, mismo rol, pendiente conserva sus enlaces, activa pierde la sesión, desactivada, ajena e inexistente, otros roles y sin sesión, auditoría), desactivación (activa y pendiente, doble, correo ocupado, ajena, otros roles, auditoría), efecto de la desactivación (inicio de sesión, token vigente, recuperación sin correo, restablecer, aceptar y reenviar), la regla (único administrador, otro activo, otro pendiente, uno mismo) y la concurrencia (dos administradores que se desactivan a la vez). Web con la API simulada ampliada.

## Risks / Trade-offs

- **Definitivo, sin reactivar** → un error al desactivar solo se corrige invitando otro correo; mitigado con la confirmación de la web. El correo desactivado queda ocupado y no se puede reutilizar.
- **Cambiarse el propio rol o desactivarse cierra la propia sesión** → es el efecto esperado del sello; la web lleva a iniciar sesión. Se acepta sin pantalla aparte.
- **Un token ya emitido sigue valiendo hasta la siguiente petición** → no hay ventana de una hora: el middleware compara el sello y la columna en cada petición.
- **El cambio de rol de una cuenta pendiente no cierra nada** → no tiene sesiones; el rol nuevo rige cuando acepte.
- **Una petición en vuelo cuando se desactiva termina con el rol anterior** → es inherente a comprobar al empezar cada petición; no se trata.
- **Cada cambio bloquea la fila de la empresa** → serializa los cambios de usuarios de una misma empresa; es raro y breve.

## Migration Plan

Una migración aditiva (`deactivated_at timestamptz` nula en `accounts`); se aplica con el migrador al desplegar, antes de la API nueva. Las cuentas existentes quedan activas. Para volver atrás se revierte el cambio y la migración; las cuentas ya desactivadas dejarían de estarlo en ese caso, así que conviene no revertir tras usarlo.
