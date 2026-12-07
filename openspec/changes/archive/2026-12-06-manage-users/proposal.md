# Proposal

## Why

El Company Admin ya invita personas y ve su lista, pero no puede corregir el rol de una cuenta ni sacar a alguien de la empresa. Esta es la última parte de 2B-2 (FR-06): cambiar roles y desactivar usuarios, con una regla que protege a la empresa: siempre queda al menos un Company Admin activo.

## What Changes

- El Company Admin cambia el rol de una cuenta de su empresa (Company Admin, HR, Manager o Employee). Si la cuenta ya tiene contraseña, sus sesiones abiertas se cierran para que el rol nuevo rija desde el primer momento.
- El Company Admin desactiva una cuenta de su empresa. **La desactivación es definitiva en el MVP**: no hay reactivar. La cuenta no puede iniciar sesión, sus sesiones abiertas se rechazan, no recibe correos de recuperación ni puede aceptar una invitación. Desactivar una cuenta pendiente equivale a cancelar su invitación.
- Una empresa siempre conserva al menos un Company Admin activo, es decir, con contraseña y no desactivado. La regla vale para cambiar un rol, para desactivar y para quien lo hace sobre su propia cuenta, y dos peticiones a la vez no pueden saltársela.
- La lista de usuarios muestra el estado «desactivada» y ofrece cambiar el rol y desactivar; la web pide una confirmación antes de desactivar porque no se puede deshacer.
- Los dos cambios quedan en la auditoría (NFR-03) con el valor anterior y el nuevo.
- **Consecuencia aceptada:** el correo de una cuenta desactivada sigue ocupado, porque el índice único no se libera; invitarlo de nuevo da el mismo conflicto que cualquier correo con cuenta.

## Capabilities

### New Capabilities
- `user-management`: cambiar el rol de una cuenta, desactivarla de forma definitiva, la regla del último Company Admin activo y las acciones de la pantalla de usuarios.

### Modified Capabilities
- `authentication`: una cuenta desactivada no inicia sesión y se rechaza en cada petición.
- `password-recovery`: una cuenta desactivada no recibe el enlace ni puede restablecer la contraseña.
- `user-invitations`: la lista distingue las cuentas desactivadas, y una cuenta desactivada no acepta la invitación ni la recibe de nuevo.

## Impact

- `Infrastructure`: una columna nueva `deactivated_at` en `accounts` con su migración, y el servicio que cambia el rol y desactiva bajo el bloqueo de la fila de la empresa. `Api`: dos endpoints bajo `/users`, la revalidación y el inicio de sesión. `Contracts`: el cambio de rol y el estado «Deactivated». `Domain`: dos acciones de auditoría.
- `Web`: las acciones en `/users`, una página de confirmación y los textos en `Texts.*.resx`.
- Migración de base de datos aditiva (una columna nula); `corehr_app` ya tiene `UPDATE` sobre `accounts`, así que no hay permisos nuevos.
- Pruebas de integración de la API con PostgreSQL real (incluida la concurrencia de la regla) y pruebas de la web con una API simulada; el recorrido contra la API real se verifica con Docker Compose.
- README y `docs/design.md`.
- Requisitos: FR-06 (administrar roles y acceso) y NFR-03 (auditoría). Con este cambio queda completa la entrega 2B-2.
