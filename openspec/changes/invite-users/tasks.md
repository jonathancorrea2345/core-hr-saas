# Tasks

Cada grupo va en su propia rama, con `/code-review` antes de integrarlo a `main` (y `/security-review`, que aplica a los dos grupos porque tocan autenticación, permisos y el aislamiento entre empresas).

## 1. T21: invitaciones en la API

- [x] 1.1 `InvitationTokenProvider` de 7 días con su clase de opciones y `POST /users/invitations` del Company Admin: crea la cuenta sin contraseña en su empresa con el rol elegido, envía el correo en el idioma de la empresa con el enlace de la web y registra la auditoría; tipos en `Contracts`; pruebas de rol permitido y no permitido, correo mal formado, duplicado en la empresa y en otra con el mismo mensaje, otros roles y sin sesión, envío fallido, idioma, enlace con la dirección configurada y auditoría
- [x] 1.2 `POST /auth/accept-invitation`: contraseña nueva con el enlace, un solo uso, vencimiento de 7 días, solo cuentas pendientes y el mismo rechazo para toda causa; pruebas de aceptación, enlace usado, vencido, falso, de otra cuenta, de recuperación, cuenta ya activa, contraseña inválida (el enlace sigue sirviendo) e inicio de sesión de una cuenta pendiente rechazado como cualquier credencial no válida
- [ ] 1.3 `GET /users` (cuentas de la empresa con correo, rol y estado) y `POST /users/{id}/invitation` (reenviar con enlace nuevo): pruebas de solo la empresa propia, otros roles, reenvío de pendiente y de activa, cuenta ajena o inexistente y que los dos enlaces se gasten juntos

## 2. T22: pantallas y cierre

- [ ] 2.1 Página `/users` del Company Admin con la lista, el formulario de invitar y el reenvío, entrada «Usuarios» en el menú y textos en español e inglés; pruebas de lista, invitar, rechazo conservando el correo, reenvío, otros roles y API caída
- [ ] 2.2 Página `/accept-invitation` anónima con su `POST`, aviso en `/login` y `Referrer-Policy: no-referrer`; pruebas de aceptación, enlace no válido, contraseña rechazada sin devolverla, sin sesión y del encabezado
- [ ] 2.3 Recorrido completo contra la API real con Docker Compose y Mailpit (invitar, leer el correo, aceptar, iniciar sesión, enlace usado, reenviar), README, `docs/design.md` y propósito de la especificación; archivar `invite-users`
