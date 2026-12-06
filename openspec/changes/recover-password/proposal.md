# Proposal

## Why

Hoy una persona que olvida su contraseña no tiene cómo recuperarla, y la API todavía no envía ningún correo. Además, un token emitido antes de cambiar la contraseña sigue valiendo hasta una hora, justo el caso en que se sospecha que otra persona tiene acceso. Esta es la primera parte de 2B-2: construye el envío de correo y el enlace de un solo uso que las invitaciones (FR-04) reutilizarán después.

## What Changes

- Una persona sin sesión pide recuperar su contraseña con su correo y recibe un enlace de un solo uso que vence en 1 hora (FR-05). La respuesta es siempre la misma, exista o no la cuenta, y no se envía correo a una cuenta de una empresa suspendida.
- Con el enlace define una contraseña nueva. Al hacerlo se levanta el bloqueo temporal y se termina la obligación de cambiar la contraseña inicial, si la tenía.
- El correo sale en el idioma por defecto de la empresa de la cuenta, y en español para el Platform Admin (NFR-05).
- Cambiar la contraseña, por recuperación o con la contraseña actual, cierra las sesiones anteriores de la cuenta: el token lleva el sello de seguridad de la cuenta y la revalidación de cada petición lo compara.
- **BREAKING**: `POST /auth/change-password` deja de responder 204 y devuelve un token nuevo, con la misma forma que el inicio de sesión, para que quien cambia su contraseña siga dentro. Solo lo consume la web, que se ajusta en este mismo cambio.
- La web agrega `/forgot-password` y `/reset-password`, con un enlace desde el inicio de sesión, y guarda el token nuevo al cambiar la contraseña.

El envío de correo va detrás de una interfaz pequeña, para que las pruebas lean los mensajes sin un servidor; en Compose usa SMTP hacia Mailpit.

## Capabilities

### New Capabilities
- `password-recovery`: solicitud de recuperación, correo con enlace de un solo uso y vencimiento, restablecimiento de la contraseña y las pantallas web que lo hacen posible.

### Modified Capabilities
- `authentication`: la revalidación de cada petición también comprueba el sello de seguridad de la cuenta, y el cambio de contraseña devuelve un token nuevo.

## Impact

- `Application` (la interfaz de envío), `Infrastructure` (envío por SMTP, plantillas del correo, proveedor de token con nombre de 1 hora) y `Api` (dos endpoints anónimos, el token con sello y la revalidación). El envío por SMTP agrega un paquete solo en `Infrastructure`. `Contracts` suma los tipos de las nuevas peticiones y de la respuesta del cambio de contraseña.
- `Web`: dos páginas, el enlace desde el inicio de sesión, el ajuste del cambio de contraseña y los textos en `Texts.*.resx`.
- Sin migración de base de datos: la cuenta ya tiene sello de seguridad y bloqueo temporal.
- `compose.yaml` y la configuración de desarrollo: servidor de correo y dirección de la web para los enlaces.
- Los tokens emitidos antes de desplegar este cambio no llevan el sello, así que se rechazan y cada persona inicia sesión de nuevo, una sola vez.
- Pruebas de integración de la API con PostgreSQL real y pruebas de la web con una API simulada; el recorrido contra la API real se verifica con Docker Compose y Mailpit.
- README y `docs/design.md`.
- Requisitos: FR-05 (recuperar contraseña) y NFR-05 (correos en español e inglés). Quedan para 2B-2: invitaciones (B) y roles y desactivación (C).
