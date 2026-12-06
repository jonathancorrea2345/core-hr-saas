# Design

## Context

Ver `proposal.md` para el motivo. La API emite el token del inicio de sesión con `Results.SignIn` y las notificaciones de la cuenta (identificador, correo, rol, empresa); la revalidación de cada petición ya lee la cuenta (rol y `MustChangePassword`) y la empresa. El inicio de sesión resuelve la empresa antes de leer la cuenta con `AccountTenantLookup` y la función `find_account_tenant`, porque las lecturas de `accounts` pasan por Row-Level Security. No existe ningún código de correo: Mailpit solo está en `compose.yaml`. La empresa guarda su idioma por defecto (`es` o `en`); la cuenta no guarda preferencia. La web ya reemite su cookie al cambiar la contraseña, con el mismo token.

## Goals / Non-Goals

**Goals:**
- Recuperar la contraseña con un enlace de un solo uso que vence en 1 hora, sin revelar si la cuenta existe.
- Cerrar las sesiones anteriores cuando la contraseña cambia, sin expulsar a quien la cambia desde la web.
- Dejar el envío de correo y el enlace listos para que las invitaciones (B) los reutilicen con otro vencimiento.

**Non-Goals:**
- Invitaciones, roles y desactivación (B y C).
- Límite de solicitudes por correo o por dirección, colas de envío y reintentos.
- Plantillas HTML, bandeja de correos enviados o preferencia de idioma por cuenta.
- Anular sesiones por otros motivos que no sean cambiar la contraseña (el rol y la desactivación llegan con C, que reutiliza el mismo sello).

## Decisions

**1. El token lleva el sello de seguridad y la revalidación lo compara.** Al iniciar sesión se agrega una notificación con el sello de la cuenta; la revalidación, que ya lee la cuenta, compara y responde 401 si no coincide o no existe la notificación. Identity cambia el sello cada vez que cambia la contraseña, así que no hay que guardar nada nuevo. Los tokens emitidos antes del despliegue no la llevan y se rechazan: cada persona inicia sesión una vez más.
*Alternativa descartada:* una lista de tokens revocados. Habría que guardarla y limpiarla, y el sello ya hace lo mismo sin estado.

**2. `POST /auth/change-password` devuelve un token nuevo.** Después de cambiar la contraseña, con el sello ya nuevo, la API arma las notificaciones con la misma función que el inicio de sesión y responde con `Results.SignIn`: misma forma que el inicio de sesión, token anterior invalidado. La web guarda el token nuevo en su cookie y fija su vencimiento al del token nuevo, y reemite la cookie sin la marca de contraseña pendiente. Cambia de 204 a 200, y solo la web lo consume.
*Alternativa descartada:* invalidar solo en el restablecimiento. Dejaría abierta la brecha del cambio normal.

**3. Dos endpoints anónimos que usan Identity.** `POST /auth/forgot-password` (`{ email }`) y `POST /auth/reset-password` (`{ email, token, newPassword }`), ambos con `AllowAnonymous`. Resuelven la empresa con `AccountTenantLookup`, como el inicio de sesión (sin empresa se buscan las cuentas sin empresa, es decir el Platform Admin), y usan `UserManager`: `GeneratePasswordResetTokenAsync` y `ResetPasswordAsync`, que validan el vencimiento, el sello y las reglas de contraseña. Al restablecer se levanta el bloqueo temporal y se borran los intentos fallidos, y `MustChangePassword` pasa a falso. `forgot-password` responde siempre 202 con el mismo cuerpo, exista o no la cuenta y aunque el envío falle; un fallo de envío solo se registra. `reset-password` responde 204, o 400 con el mismo problema de enlace no válido o vencido sea cual sea la causa (token, correo o cuenta), y con el motivo cuando es la contraseña.
*Alternativa descartada:* un código de seis dígitos en lugar de un enlace. Pide teclearlo y las invitaciones (B) quieren un enlace.

**4. Un proveedor de token con nombre y su propio vencimiento.** `PasswordRecoveryTokenProvider` deriva de `DataProtectorTokenProvider<Account>` con opciones propias (derivadas de `DataProtectionTokenProviderOptions`) y vencimiento de 1 hora; se registra con ese nombre y es el `PasswordResetTokenProvider` de Identity. Las opciones por defecto de Identity se comparten entre todos los proveedores de ese tipo, por eso cada vencimiento necesita su propia clase de opciones: B agrega otro proveedor de 7 días sin cambiar este. Las pruebas de vencimiento sustituyen las opciones por una duración ya vencida.

**5. Envío de correo detrás de una interfaz pequeña.** `IMailSender` con un mensaje (`To`, `Subject`, `Body`) vive en `Application`; `SmtpMailSender` en `Infrastructure` usa MailKit y toma `Mail:Host`, `Mail:Port` y `Mail:From` de la configuración (en Compose `mail:1025`, sin cifrado ni autenticación porque es Mailpit; la API no arranca si falta `Mail:Host`). Las pruebas registran un remitente que guarda los mensajes. La interfaz tiene una necesidad real: probar sin servidor. El cuerpo es texto plano y el enlace se codifica, así que no hay HTML que escapar.
*Alternativa descartada:* `System.Net.Mail.SmtpClient`, que Microsoft no recomienda para código nuevo.

**6. Idioma y enlace.** El idioma es el `DefaultLanguage` de la empresa de la cuenta, o español para el Platform Admin; el texto vive en una clase de `Infrastructure` con un diccionario por idioma, sin recursos. El enlace es `{Web:BaseUrl}/reset-password?email=…&token=…`, con la dirección base de la configuración y no de la petición, para que un encabezado `Host` falso no pueda cambiar adónde apunta el correo. El código viaja en Base64 de URL.

**7. Pantallas de la web como la del inicio de sesión.** `/forgot-password` y `/reset-password` son páginas del servidor que envían un `POST` a endpoints mínimos con antiforgery y redirigen. `POST /forgot-password` redirige a `/forgot-password?sent=true`, con el mismo aviso siempre; `POST /reset-password` lleva el correo y el código en campos ocultos, y redirige a `/login?reset=true` si sirvió, a `/reset-password?...&error=rejected` si la contraseña no cumple y a `/reset-password?error=invalid-link` si el enlace no sirve. La contraseña nunca va en la dirección ni vuelve al navegador. La respuesta de `/reset-password` lleva `Referrer-Policy: no-referrer`. Ambas páginas son anónimas y `/login` enlaza a la primera.

**8. Textos y pruebas.** Todos los textos de la web van en `Texts.es.resx` y `Texts.en.resx`. La API se prueba con PostgreSQL real y el remitente de pruebas: sello (sesión vieja a 401), cambio de contraseña con token nuevo, solicitud (existente, inexistente, empresa suspendida, Platform Admin, idioma), restablecimiento (correcto, usado, vencido, falso, contraseña inválida, bloqueo, contraseña inicial) y que la respuesta de la solicitud sea idéntica en todos los casos. La web se prueba con una API simulada ampliada.

## Risks / Trade-offs

- **La solicitud tarda más cuando la cuenta existe** (el envío por SMTP es síncrono) → permite adivinar por tiempo qué correos existen. Se acepta en un MVP porque FR-05 exige respuesta igual y no tiempo igual; una cola de envío lo cerraría después.
- **Quien conoce un correo puede provocar varios correos** → no hay límite de solicitudes; queda fuera del alcance, igual que el límite de intentos de otros endpoints.
- **Dos enlaces pedidos seguidos siguen sirviendo hasta que uno se use** → al usarse el sello cambia y el otro deja de servir. Un enlace pendiente no sirve para nada después.
- **El código viaja en la dirección** → queda en el historial del navegador y no se envía a otros sitios (`Referrer-Policy`); la web no registra la cadena de consulta. El enlace vence en 1 hora y sirve una vez.
- **Los tokens anteriores al despliegue dejan de valer** → cada persona inicia sesión de nuevo una vez; es el efecto buscado del sello.
- **Cambia el contrato de `change-password`** → la web y sus pruebas se ajustan en este mismo cambio; se despliegan juntas.
- **El correo depende de un servidor externo** → si falla, la persona no se entera (misma respuesta) y puede pedirlo de nuevo; el fallo queda en el registro de la API.

## Migration Plan

Sin migraciones de base de datos. Se despliegan la API y la web juntas porque cambia el contrato de `change-password`; la configuración nueva (`Mail__*`, `Web__BaseUrl`) se define antes en Compose. Para volver atrás se revierte el cambio; las sesiones abiertas con el sello siguen siendo válidas con el código anterior, que no lo comprueba.
