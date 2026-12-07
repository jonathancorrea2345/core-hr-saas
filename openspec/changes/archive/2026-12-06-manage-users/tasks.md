# Tasks

Cada grupo va en su propia rama, con `/code-review` y `/security-review` antes de integrarlo a `main`: los dos grupos tocan autenticación, permisos y el aislamiento entre empresas.

## 1. T23: desactivar y cambiar roles en la API

- [x] 1.1 Columna `deactivated_at` con su migración y `Account.Deactivate`; servicio `UserAdministration` con el bloqueo de la empresa, la regla del último Company Admin activo y la auditoría; `POST /users/{id}/deactivation` y el estado `Deactivated` en `GET /users`; pruebas de desactivar una cuenta activa y una pendiente, doble desactivación, ajena e inexistente, otros roles y sin sesión, auditoría, correo que sigue ocupado, la regla (único, otro activo, otro pendiente, uno mismo) y la concurrencia de dos administradores que se desactivan a la vez
- [x] 1.2 Efecto de la desactivación en cada puerta: el middleware rechaza la sesión, el inicio de sesión responde como una credencial incorrecta, recuperar contraseña no envía correo ni restablece, y aceptar y reenviar la invitación se rechazan; pruebas de cada una, incluido un enlace anterior a la desactivación
- [x] 1.3 `PUT /users/{id}/role`: cambia el rol de una cuenta de la empresa, rota el sello solo si la cuenta tiene contraseña y audita rol anterior y nuevo; pruebas de los cuatro roles, rol no permitido, mismo rol, cuenta pendiente que conserva sus enlaces, cuenta activa que pierde la sesión, cuenta desactivada, ajena e inexistente, otros roles y sin sesión, y la regla del último Company Admin

## 2. T24: pantallas y cierre

- [x] 2.1 En `/users`, selector de rol con su botón y «Desactivar» por cuenta, estado «desactivada» sin acciones, página de confirmación de la desactivación, y textos en español e inglés; pruebas de cambiar el rol, confirmar y cancelar, el último Company Admin, la cuenta propia, otros roles y la API caída
- [x] 2.2 Recorrido completo contra la API real con Docker Compose (cambiar un rol y ver la sesión cerrada, desactivar y comprobar que no inicia sesión ni recupera, intentar quitar al último administrador), README, `docs/design.md` con los riesgos aceptados y propósito de las especificaciones; archivar `manage-users`
