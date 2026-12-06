# Design

## Context

Ver `proposal.md` para el motivo. Hoy el aislamiento se apoya en `app.tenant_id`, que el interceptor de conexión fija al abrirla (nivel de sesión). `companies` solo deja ver la fila cuyo `id` es la empresa actual, y `accounts` deja ver las cuentas de esa empresa, o las que no tienen empresa cuando no hay ninguna (el Platform Admin). El Platform Admin, por tanto, no ve ninguna empresa. El token no se vuelve a comprobar después de emitirse.

## Goals / Non-Goals

**Goals:**
- Que el Platform Admin administre empresas sin ver nunca datos de una empresa, tampoco con SQL directo.
- Que una suspensión o una cuenta borrada se noten en la siguiente petición.
- Que la contraseña inicial que conoce el Platform Admin deje de servir en el primer ingreso.

**Non-Goals:**
- Pantallas: van en un cambio aparte.
- Anular los tokens ya emitidos al cambiar la contraseña; siguen vigentes hasta que venzan (1 hora).
- Desactivar cuentas y administrar roles (2B-2). La revalidación comprueba hoy que la cuenta exista; la marca de "desactivada" se agrega con 2B-2.
- Leer el registro de auditoría desde la API. Solo se escribe.

## Decisions

**1. El Platform Admin usa funciones restringidas, no una política abierta.** Una migración crea `list_companies()`, `register_company(...)` y `set_company_status(...)`, con `SECURITY DEFINER`, dueñas del rol de migraciones, con `search_path` fijo y `EXECUTE` solo para `corehr_app`. Las políticas de `companies` y `accounts` no cambian. Es el patrón que ya usa `find_account_tenant`.
*Alternativa descartada:* una política `USING (current_setting('app.platform_admin') = 'on')`. Abriría toda la tabla a quien la API marque como Platform Admin, y un error al fijar el ajuste la dejaría abierta para todos. La API decide qué rol ejecuta cada función; la base limita lo que la función puede hacer.

**2. El registro es una sola transacción en una sola conexión.** Un servicio de Infrastructure abre la transacción, llama a `register_company`, cambia la empresa **solo dentro de la transacción** (`set_config('app.tenant_id', <id nuevo>, true)`, que vuelve al valor de la sesión al terminar) y crea la cuenta con `UserManager`. Si algo falla, no queda nada. Un correo repetido lo detecta el índice único de la base, porque la comprobación previa de Identity solo ve la empresa actual.
*Alternativa descartada:* que `register_company` inserte también la cuenta con SQL. Duplicaría el armado de la cuenta (sello de seguridad, campos normalizados) fuera de `Account.Create`.

**3. Revalidación con un middleware.** Después de fijar la empresa, una sola consulta lee de la cuenta si existe y si debe cambiar su contraseña, y de su empresa el estado. Rechaza con 401 si la cuenta no existe o la empresa está suspendida. El Platform Admin no mira ninguna empresa. Es una consulta por petición, aceptable para un MVP.
*Alternativa descartada:* tokens de unos 5 minutos con renovación. Retrasa el corte y agrega renovación.

**4. Cambio obligatorio con una columna.** `accounts.must_change_password` (por defecto `false`; `true` en las cuentas creadas por el registro). El mismo middleware responde 403 con un problema que lo indica, salvo en los endpoints marcados como permitidos (`GET /auth/me` y `POST /auth/change-password`). El cambio usa `UserManager.ChangePasswordAsync`, que verifica la actual y aplica las reglas de contraseña, y luego limpia la marca. Rechazar una contraseña nueva igual a la actual es una comprobación propia.

**5. Auditoría en una tabla de solo inserción.** `audit_entries` guarda `tenant_id`, la cuenta, el momento en UTC, la acción, el campo y los valores anterior y nuevo. Tiene política por empresa y `GRANT SELECT, INSERT` solo. La edición de configuración escribe una fila por campo cambiado en el mismo guardado que el cambio. La suspensión y la reactivación las escribe la propia `set_company_status`, porque el Platform Admin no tiene empresa con la que cumplir la política.

**6. Endpoints.** `POST /companies`, `GET /companies`, `POST /companies/{id}/suspend` y `POST /companies/{id}/reactivate` para el Platform Admin; `GET /company` y `PUT /company` para el Company Admin, con la empresa tomada del token; `POST /auth/change-password` para cualquier cuenta. La autorización por rol usa políticas con nombre.

**7. Validación en el dominio.** `Company` valida el idioma y la zona horaria (`TimeZoneInfo.TryFindSystemTimeZoneById`) al crearse y al editarse; el identificador no tiene forma de cambiar. Los contratos nuevos van en `Contracts`, y `CurrentAccountResponse` suma `MustChangePassword`, un campo nuevo que no rompe a quien ya lo consume.

## Risks / Trade-offs

- **Las funciones concentran privilegio** → fijan `search_path`, califican los nombres de tablas y exponen solo identificador, nombre, estado y fecha. Una prueba comprueba que el rol de aplicación no lee `companies` ni `accounts` ajenas directamente.
- **El registro cambia la empresa dentro de la transacción** y eso es justo lo que el aislamiento evita fuera → queda confinado a un servicio, con una prueba que verifica que al terminar la conexión vuelve a su empresa.
- **Una consulta más por petición** → aceptable ahora; un caché corto sería la salida si se mide un problema, a costa de un corte menos inmediato.
- **Tokens vigentes tras cambiar la contraseña** → siguen valiendo hasta 1 hora; hoy la revalidación solo mira existencia y empresa.
- **Zonas horarias en el contenedor** → la imagen `aspnet` debe resolver identificadores IANA; una prueba en el entorno de Docker lo confirma.

## Migration Plan

Una migración agrega la columna, la tabla `audit_entries` con su política y permisos, y las tres funciones. `Down` las elimina en orden inverso. Las cuentas existentes quedan con `must_change_password = false`, así que los datos demo no cambian.
