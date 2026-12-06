# Design

## Context

Ver `proposal.md` para el motivo. La web usa páginas estáticas del servidor (`[ExcludeFromInteractiveRouting]`) y endpoints mínimos para los formularios (`/login`, `/logout`). Al iniciar sesión guarda en una cookie cifrada el token de la API y las notificaciones de la cuenta (correo, rol, empresa). `ApiAuthClient` es el único cliente de la API que existe y no usa el token. La API ya expone todo lo necesario (`/companies`, `/company`, `/auth/change-password`) y responde 401 a una sesión revalidada y rechazada, 403 a una cuenta que debe cambiar su contraseña, 400 a datos inválidos y 409 a duplicados.

## Goals / Non-Goals

**Goals:**
- Usar la API desde la web con el token de la sesión, sin que el navegador lo vea.
- Que una sesión rechazada por la API termine en el inicio de sesión, y que una contraseña inicial pendiente lleve a cambiarla.
- Que los formularios conserven lo escrito cuando la API los rechaza.

**Non-Goals:**
- Cambios en la API o en la base de datos.
- Páginas interactivas de Blazor, paginación, búsqueda o detalle de una empresa: la lista es corta en un MVP.
- Ver el registro de auditoría, anular tokens ya emitidos o recuperar contraseñas (2B-2).

## Decisions

**1. Un cliente de la API con el token de la sesión.** Un `HttpClient` tipado nuevo (`ApiCompaniesClient`) usa un `DelegatingHandler` que toma el token de la cookie de la petición actual y lo envía como `Bearer`. Cada llamada devuelve un resultado con estado, no excepciones: correcto, rechazado por datos (con el motivo que da la API), sesión rechazada (401), contraseña inicial pendiente (403) o no disponible. Es el mismo estilo que `SignInOutcome`.
*Alternativa descartada:* poner el token en cada página. Repetiría la lectura de la cookie y el manejo de errores en cada pantalla.

**2. Formularios: páginas con formulario del servidor donde hay que conservar lo escrito, endpoints mínimos donde se toca la cookie.** El registro de empresa y la configuración son páginas con `EditForm` y `[SupplyParameterFromForm]` (antiforgery incluido): ante un rechazo vuelven a mostrarse con lo escrito y el motivo, salvo la contraseña. Cambiar la contraseña, suspender y reactivar son endpoints `POST` con redirección, como `/login`, porque cambiar la contraseña reemite la cookie y los otros dos no necesitan conservar nada.
*Alternativa descartada:* endpoints para todo. Perder lo escrito en el registro, con 6 campos, sería incómodo.

**3. Contraseña inicial pendiente con una notificación y un middleware.** Al iniciar sesión, la web ya consulta `/auth/me`, que informa `MustChangePassword`; ese valor se guarda como notificación de la cookie. Un middleware de la web lleva a `/change-password` toda petición `GET` de una página mientras la notificación exista, salvo `/change-password`, `/logout`, `/culture` y los recursos estáticos. Al cambiarla, la web reemite la cookie sin la notificación, con el mismo token y la misma caducidad, así que no hay que iniciar sesión otra vez. Si la API responde 403 igualmente (la notificación quedó vieja), el resultado «contraseña inicial pendiente» lleva a la misma pantalla.

**4. Sesión rechazada con un endpoint de salida.** Cuando el cliente devuelve «sesión rechazada», la página navega a `GET /session-ended`, que cierra la cookie y redirige a `/login` con un aviso. Es un `GET` con efecto, pero solo borra la cookie de quien lo llama.
*Alternativa descartada:* cerrar la sesión desde la propia página: ya puede haber empezado a escribirse la respuesta.

**5. Acceso por rol con políticas.** `PlatformAdmin` y `CompanyAdmin` son políticas de la web que miran la notificación de rol de la cookie; la API vuelve a comprobar el rol, así que la web solo evita mostrar pantallas que no corresponden. El menú se arma con las mismas políticas. «Cambiar contraseña» lo ve toda cuenta autenticada.

**6. La lista de zonas horarias sale de `TimeZoneInfo.GetSystemTimeZones()`.** Es la misma fuente con la que la API valida, de modo que ofrecen y aceptan lo mismo en cada entorno: identificadores IANA en los contenedores y de Windows en el desarrollo local sin contenedores.

**7. Textos y pruebas.** Todos los textos nuevos van en `Texts.es.resx` y `Texts.en.resx`, incluidos los motivos de error que la web traduce según el estado de la API (los mensajes de la API están en inglés y no se muestran tal cual). Las pruebas de la web usan una API simulada con un `HttpMessageHandler`, como `SignInTests`; el recorrido completo contra la API real se comprueba una vez con Docker Compose.

## Risks / Trade-offs

- **`GET /session-ended` cierra la sesión de quien lo abra** → solo afecta a su propia cookie; un tercero puede, como mucho, hacer que alguien vuelva a iniciar sesión. Aceptable en un MVP.
- **La notificación `MustChangePassword` de la cookie puede quedar vieja** → el 403 de la API cubre ese caso y la reemisión al cambiarla evita que quede mal después.
- **Cada página repite la llamada a la API** → sin caché; la lista de empresas y la configuración son consultas pequeñas.
- **Los mensajes de error de la API no se muestran tal cual** → la web traduce por código de estado y por el motivo conocido (identificador o correo repetido, datos inválidos); un motivo desconocido muestra un texto general.
- **Zonas horarias de Windows en el desarrollo local** → la lista local ofrece identificadores de Windows, que su propia API también acepta; los datos guardados allí no se reutilizan en los contenedores.

## Migration Plan

Sin migraciones ni cambios de API. Se despliega con la web. Para volver atrás basta quitar las páginas y el middleware.
