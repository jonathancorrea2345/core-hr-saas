# Proposal

## Why

Hoy un Company Admin solo existe porque el Platform Admin registra su empresa; no hay forma de que sume a las demás personas de su empresa. Esta es la segunda parte de 2B-2 (FR-04): el Company Admin invita a una persona por correo y ella define su propia contraseña con un enlace de un solo uso que vence. Reutiliza el envío de correo, los textos por idioma y el patrón de enlace que construyó `recover-password`.

## What Changes

- El Company Admin invita a una persona con su correo y un rol de empresa (Company Admin, HR, Manager o Employee). La cuenta nace en su empresa, sin contraseña, y no puede iniciar sesión hasta aceptar la invitación.
- La persona recibe un correo, en el idioma por defecto de la empresa, con un enlace de un solo uso que vence en 7 días. Con él define su contraseña y queda activa.
- El Company Admin ve en `/users` la lista de las cuentas de su empresa (correo, rol y estado pendiente o activa), invita desde allí y reenvía la invitación de una cuenta pendiente. Reenviar genera un enlace nuevo.
- Un correo que ya tiene una cuenta, en cualquier empresa, se rechaza con el mismo mensaje y sin decir dónde existe.
- La invitación queda en la auditoría (NFR-03): quién invitó, a qué cuenta y con qué rol.
- La web agrega `/users` (solo Company Admin), `/accept-invitation` (anónima) y un aviso en `/login` cuando la invitación se aceptó.

Cambiar el rol de una cuenta y desactivarla (FR-06) queda para el siguiente cambio, que se apoya en esta misma lista.

## Capabilities

### New Capabilities
- `user-invitations`: invitar a una persona a la empresa, correo con enlace de un solo uso y vencimiento, aceptar la invitación, lista de cuentas con su estado, reenvío y las pantallas web que lo hacen posible.

### Modified Capabilities
- `authentication`: una cuenta con invitación pendiente no puede iniciar sesión.

## Impact

- `Infrastructure`: un segundo proveedor de token con su propia clase de opciones y 7 días, el servicio que invita, reenvía y acepta, y el texto del correo de invitación por idioma. `Api`: endpoints `/users` del Company Admin y uno anónimo para aceptar. `Contracts`: los tipos de las peticiones y respuestas. `Domain`: una acción de auditoría nueva.
- `Web`: dos páginas, el menú del Company Admin, el aviso en `/login` y los textos en `Texts.*.resx`.
- Sin migración de base de datos: la cuenta ya admite contraseña nula y la auditoría ya existe.
- Los tokens de recuperación y de invitación no se intercambian: cada proveedor tiene su propósito y su vencimiento.
- Pruebas de integración de la API con PostgreSQL real y pruebas de la web con una API simulada; el recorrido contra la API real se verifica con Docker Compose y Mailpit.
- README y `docs/design.md`.
- Requisitos: FR-04 (invitar usuarios) y NFR-05 (correos en español e inglés). Queda para 2B-2: roles y desactivación (C).
