# Design

## Context

Ver `proposal.md` para el motivo. `recover-password` dejó construido el envío de correo (`IMailSender`, `SmtpMailSender`, el remitente de pruebas), el enlace con `Web:BaseUrl`, el texto por idioma en una clase de `Infrastructure` y un proveedor de token con nombre y vencimiento propio (`PasswordRecoveryTokenProvider`, 1 hora). La cuenta (`Account`) hereda de `IdentityUser`: admite `PasswordHash` nulo y su sello de seguridad cambia al definir la contraseña. El inicio de sesión ya verifica una contraseña falsa cuando la cuenta no tiene hash, así que una cuenta sin contraseña se rechaza igual que una credencial incorrecta. El correo es único entre todas las empresas (índice único sobre `normalized_email`), pero Row-Level Security solo deja ver las cuentas de la empresa del usuario; `CompanyRegistration` ya convierte la violación de unicidad (`23505`) en un conflicto. La auditoría (`AuditEntry`) ya guarda quién, cuándo y qué.

## Goals / Non-Goals

**Goals:**
- Que el Company Admin invite a una persona con un rol y que ella defina su contraseña con un enlace de un solo uso que vence en 7 días.
- Que el Company Admin vea el estado de las cuentas de su empresa y pueda reenviar una invitación.
- Dejar la lista de cuentas lista para que el siguiente cambio (roles y desactivación) agregue sus acciones.

**Non-Goals:**
- Cambiar el rol de una cuenta, desactivarla o la regla de un Company Admin activo por empresa (C).
- Cancelar una invitación pendiente, invitar en lote, o invitar por empresa desde el Platform Admin.
- Vincular la cuenta con un empleado (llega con el módulo de empleados).
- Límite de invitaciones por correo o por administrador.

## Decisions

**1. La cuenta se crea al invitar, sin contraseña, y «pendiente» es no tener contraseña.** Se crea con `UserManager.CreateAsync` sin contraseña, en la empresa del Company Admin autenticado y con el rol elegido; `MustChangePassword` es falso porque la persona define su propia contraseña. El estado de la lista se deduce de `PasswordHash` nulo, sin columna ni tabla nuevas. El inicio de sesión no cambia: ya rechaza igual una cuenta sin hash.
*Alternativa descartada:* una tabla de invitaciones y crear la cuenta al aceptar. Habría que agregar tabla, migración, Row-Level Security y vencimiento propios para guardar lo que la cuenta ya expresa, y el administrador no podría ver la invitación en la misma lista.

**2. Un segundo proveedor de token, `InvitationTokenProvider`, de 7 días.** Deriva de `DataProtectorTokenProvider<Account>` con su propia clase de opciones (`InvitationTokenProviderOptions`, nombre `Invitation`), como el de recuperación. No es el `PasswordResetTokenProvider`: se usa con `GenerateUserTokenAsync` y `VerifyUserTokenAsync` y un propósito propio (`AcceptInvitation`). Como el nombre y el propósito van dentro del código, uno de recuperación no sirve como invitación ni al revés. El sello de seguridad también va dentro, así que definir la contraseña lo gasta y deja de servir cualquier otro enlace pendiente de esa cuenta, incluido el de un reenvío.

**3. Aceptar es `POST /auth/accept-invitation`, anónimo, que usa Identity.** Recibe `{ email, token, newPassword }`, resuelve la empresa con `AccountTenantLookup` como el inicio de sesión, exige que la cuenta no tenga contraseña, verifica el código con el proveedor de invitación y define la contraseña con `AddPasswordAsync` (que aplica las reglas y cambia el sello). Responde 204, o 400 con el mismo problema de enlace no válido o vencido sea cual sea la causa (código falso, de recuperación, vencido, usado, correo desconocido, cuenta ya activa) y con el motivo cuando es la contraseña; en ese caso el enlace sigue sirviendo porque nada se guarda. Una cuenta con contraseña no se puede activar de nuevo por aquí.

**4. Endpoints del Company Admin bajo `/users`.** `POST /users/invitations` (`{ email, role }`, 201 con la cuenta), `GET /users` (lista de la empresa) y `POST /users/{id}/invitation` (reenviar, 204). Los tres usan la política `CompanyAdmin`; la empresa sale del usuario autenticado y las lecturas pasan por el filtro de EF Core y Row-Level Security, así que una cuenta de otra empresa no existe para el Company Admin (404 sin distinguir inexistente de ajena). El rol se valida contra los cuatro de empresa: `PlatformAdmin` o un valor desconocido se rechazan.

**5. Duplicado por violación de unicidad, con un solo mensaje.** Identity valida el correo con una búsqueda que Row-Level Security limita a la empresa, así que un correo de otra empresa pasa la validación y falla en el índice único. Se captura `23505` como hace `CompanyRegistration` y el correo repetido, de la empresa o de otra, responde el mismo 409: «ya existe una cuenta con este correo». No dice en qué empresa, que es lo que no debe salir de una empresa a otra. Revela que el correo está tomado, lo mínimo que el administrador necesita para entender por qué no se invitó.

**6. El correo y el enlace repiten el patrón de recuperación.** El texto vive en una clase de `Infrastructure` con un diccionario por idioma (idioma por defecto de la empresa) y el enlace es `{Web:BaseUrl}/accept-invitation?email=…&token=…`, con el código en Base64 de URL. La diferencia con `forgot-password` es que aquí quien pide es un administrador autenticado, no un anónimo: si el correo no puede enviarse, el administrador debe saberlo. La cuenta queda creada y pendiente, la API responde un error de envío y la invitación se puede reenviar desde la lista.

**7. Auditoría de la invitación.** Una entrada `account.invited` por invitación: la cuenta del administrador, la empresa, el momento, el identificador de la cuenta invitada en `Field` y su rol en `NewValue`. No lleva el correo, para no guardar datos personales en un registro que no se cambia ni se borra. El reenvío no se audita: no cambia ningún dato.

**8. Pantallas de la web con el patrón existente.** `/users` es una página del servidor de la política `CompanyAdmin` con la lista, el formulario de invitar (renderizado con `EditForm`, para conservar el correo si la API rechaza) y un botón de reenviar por cuenta pendiente, con `POST` mínimos con antiforgery que redirigen. `/accept-invitation` es anónima, como `/reset-password`: formulario HTML con el correo y el código en campos ocultos, `POST /accept-invitation`, `Referrer-Policy: no-referrer` y las mismas redirecciones (`/login?accepted=true`, `?error=invalid-link`, `?error=rejected&reason=…`, `?error=unavailable`). El menú del Company Admin suma «Usuarios». Todos los textos van en `Texts.es.resx` y `Texts.en.resx`.

**9. Pruebas.** La API se prueba con PostgreSQL real y el remitente de pruebas: invitar (rol, rol no permitido, correo mal formado, duplicado en la empresa y en otra, otros roles y sin sesión, envío fallido, auditoría), el correo (idioma, enlace con la dirección configurada), aceptar (correcto, usado, vencido sustituyendo las opciones del proveedor, falso, de otra cuenta, código de recuperación, cuenta activa, contraseña inválida), la lista (solo la empresa, otros roles), el reenvío (pendiente, activa, ajena) y que una cuenta pendiente no inicie sesión. La web se prueba con la API simulada ampliada.

## Risks / Trade-offs

- **Una cuenta pendiente puede activarse también con «olvidé mi contraseña»** → `forgot-password` envía el enlace de 1 hora a cualquier cuenta con correo, pendiente o no, y restablecer define la contraseña. Da el mismo poder que la invitación a quien controla el buzón, así que no se cierra; sirve de segunda vía cuando la invitación vence.
- **Los 7 días son largos para un enlace que da acceso a una cuenta** → mitigado porque sirve una sola vez, solo a la cuenta pendiente que lo recibió y porque el administrador puede reenviar. Sin cancelar invitaciones, una invitación equivocada solo se corrige cuando C permita desactivar la cuenta.
- **El correo ya tomado se confirma al administrador** → es el mínimo necesario para que sepa por qué falla; no revela la empresa.
- **El envío es síncrono y falla visiblemente** → aquí es lo deseado (el administrador reintenta); a diferencia de `forgot-password`, que no revela nada.
- **Sin límite de invitaciones** → un Company Admin puede enviar muchos correos; queda fuera del alcance, igual que en la recuperación.
- **El rol Company Admin se puede invitar sin límite** → hasta que C agregue desactivar, una cuenta invitada con ese rol no se puede quitar. Se acepta en el MVP y C lo cierra.

## Migration Plan

Sin migraciones de base de datos. La configuración nueva no existe: el correo y `Web:BaseUrl` ya los definió `recover-password`. Para volver atrás se revierte el cambio; las cuentas pendientes ya creadas quedan sin contraseña y se pueden activar con «olvidé mi contraseña».
