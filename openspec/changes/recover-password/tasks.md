# Tasks

Cada grupo va en su propia rama, con `/code-review` antes de integrarlo a `main` (y `/security-review`, que aplica a los tres grupos porque tocan autenticación o la sesión).

## 1. T18: sello de seguridad en el token y cambio de contraseña con token nuevo

- [x] 1.1 Notificación del sello de seguridad en el token del inicio de sesión y comparación en la revalidación de cada petición; pruebas de token anterior a un cambio de contraseña, token sin sello, y que una petición con el sello vigente siga aceptándose
- [x] 1.2 `POST /auth/change-password` devuelve un token nuevo (misma función que arma las notificaciones del inicio de sesión) e invalida el anterior; tipo de respuesta en `Contracts`; pruebas de cambio con y sin obligación, de contraseña actual incorrecta (el token actual sigue valiendo) y de contraseña inválida
- [x] 1.3 La web guarda el token nuevo y su vencimiento en la cookie al cambiar la contraseña, sin volver a iniciar sesión; ajusta el cliente, el endpoint `/change-password` y la API simulada de las pruebas

## 2. T19: correo y recuperación en la API

- [ ] 2.1 `IMailSender` en `Application`, `SmtpMailSender` con MailKit en `Infrastructure`, configuración `Mail__*` y `Web__BaseUrl` en `compose.yaml` y en la configuración de desarrollo, y un remitente de pruebas que guarda los mensajes; prueba del envío contra un servidor SMTP de pruebas
- [ ] 2.2 `PasswordRecoveryTokenProvider` de 1 hora y `POST /auth/forgot-password` con respuesta idéntica, sin correo para empresa suspendida, idioma de la empresa (español para el Platform Admin) y enlace con la dirección configurada; pruebas de cuenta existente, inexistente, empresa suspendida, Platform Admin, idioma, correo mal formado y envío que falla
- [ ] 2.3 `POST /auth/reset-password`: contraseña nueva con el enlace, un solo uso, vencimiento, bloqueo temporal levantado y obligación de contraseña inicial terminada; pruebas de enlace usado, vencido, falso, de otra cuenta, contraseña inválida (el enlace sigue sirviendo) y sesiones anteriores rechazadas

## 3. T20: pantallas y cierre

- [ ] 3.1 Páginas `/forgot-password` y `/reset-password`, endpoints `POST`, enlace desde `/login`, aviso de contraseña restablecida e `Referrer-Policy: no-referrer`, con los textos en español e inglés; pruebas de aviso idéntico, enlace no válido, contraseña rechazada sin devolverla, sin sesión y del encabezado
- [ ] 3.2 Recorrido completo contra la API real con Docker Compose y Mailpit (pedir, leer el correo, restablecer, iniciar sesión, enlace usado), README, `docs/design.md` y propósito de la especificación; archivar `recover-password`
