# Core HR SaaS: Diseño técnico (v1)

Estado: **Aprobado** (2026-12-05)

Requerimientos: [requirements.md](requirements.md)

## 1. Decisiones

| Tema | Decisión |
|---|---|
| Plataforma | .NET 10 (LTS) |
| Web | Blazor Web App; solo consume la API |
| Componentes de interfaz | MudBlazor, diseño adaptable; reemplaza el Bootstrap de la plantilla |
| API | ASP.NET Core |
| Base de datos | PostgreSQL con Entity Framework Core |
| Multiempresa | Tablas compartidas con `tenant_id`, filtros de consulta de EF Core y Row-Level Security |
| Autenticación | ASP.NET Core Identity en la API; sin SSO en la v1 |

## 2. Estructura de la solución

```text
src/
  CoreHr.Domain          Entidades, objetos de valor y reglas de negocio
  CoreHr.Application     Casos de uso y puertos, organizados por funcionalidad
  CoreHr.Infrastructure  EF Core, Identity, correo, CSV
  CoreHr.Api             Endpoints HTTP, autenticación y autorización
  CoreHr.Contracts       Tipos de petición y respuesta compartidos con la web
  CoreHr.Web             Blazor Web App
tests/
  CoreHr.Domain.Tests
  CoreHr.Application.Tests
  CoreHr.Api.IntegrationTests   PostgreSQL real en contenedores
```

Las dependencias apuntan hacia adentro: Domain no depende de nada, Application de Domain e Infrastructure de Application. Api las compone. Web solo referencia Contracts.

Funcionalidades: Companies, Users, Employees, Organization, OrgChart.

## 3. Aislamiento entre empresas

- La empresa (tenant) proviene del usuario autenticado, nunca de un parámetro de la petición.
- Al abrir una conexión a la base de datos se establece la empresa actual (`app.tenant_id`) para las políticas de Row-Level Security; queda vacía cuando no hay empresa. Un pooler que comparta conexiones por transacción, como PgBouncer en modo transacción, obligaría a cambiar esto.
- El rol de base de datos de la aplicación no es superusuario, no es dueño de las tablas y no puede saltarse Row-Level Security. Las migraciones usan otro rol.
- Las restricciones de unicidad incluyen `tenant_id`.
- Las pruebas de integración demuestran que una empresa no puede leer ni modificar datos de otra.

## 3.1 Inicio de sesión

- La API emite un token al iniciar sesión (`POST /auth/login`) y toma la empresa del token en cada petición.
- La web recibe correo y contraseña en una página renderizada en el servidor (formulario HTML con token antiforgery), llama a la API y guarda el token de la API en su propia cookie de sesión: cifrada, `HttpOnly`, `Secure` y `SameSite=Lax`. El navegador nunca ve el token de la API.
- La cookie caduca junto con el token (1 hora) y no se renueva sola.
- Un inicio de sesión rechazado responde igual en todos los casos; solo se distingue que la API no esté disponible.
- Las claves de DataProtection de la API y de la web se guardan en volúmenes (`/keys`, configuradas con `DataProtection__KeysPath`) para que las sesiones sobrevivan a un reinicio. Cada aplicación usa su propio nombre de aplicación.
- La API revalida en cada petición que la cuenta exista, que su empresa esté activa y que el token lleve el sello de seguridad vigente de la cuenta (401 en caso contrario). Cambiar o restablecer la contraseña cambia el sello: los tokens anteriores dejan de valer. `POST /auth/change-password` responde un token nuevo con la forma del inicio de sesión, y la web lo guarda en su cookie con su propio vencimiento para no expulsar a quien cambia la contraseña.

## 3.2 Pantallas de administración de empresas

- La web llama a la API con el token de la sesión, que solo vive dentro de la cookie cifrada: un cliente tipado lo lee y devuelve un estado (correcto, rechazado con su motivo, sesión rechazada, contraseña inicial pendiente, sin permiso o no disponible), de modo que ninguna página maneja excepciones de red.
- Una sesión que la API rechaza (401, como cuando la empresa se suspende) lleva a `GET /session-ended`, que cierra la cookie y redirige a `/login?error=session-ended`.
- Una cuenta con contraseña inicial pendiente lleva una marca en la cookie; un middleware la redirige a `/change-password` desde cualquier otra página. Es una comodidad: quien lo impone es la API (403). Al cambiarla se reemite la cookie sin la marca, con el mismo token y la misma caducidad.
- `/companies` (lista, suspender y reactivar) y `/companies/new` son del Platform Admin; `/company` es del Company Admin; `/change-password` es de toda cuenta. Otro rol recibe `/not-found`, sin datos ni pistas de que la página existe. La API repite siempre la comprobación del rol.
- Los formularios que deben conservar lo escrito (registro y configuración) son páginas con `EditForm` renderizadas en el servidor: ante un rechazo vuelven con lo escrito y el motivo, nunca con la contraseña. Cambiar la contraseña, suspender y reactivar son `POST` con redirección. Todos validan el token antiforgery.
- Las listas de zonas horarias salen de `TimeZoneInfo.GetSystemTimeZones()`, la misma fuente con la que valida la API; cada `<option>` lleva `selected`, porque el navegador ignora el valor puesto en el `<select>`. Una zona guardada que el servidor no lista se sigue ofreciendo.


## 3.2 Administración de empresas

- El Platform Admin no tiene empresa, así que Row-Level Security le oculta `companies`. En lugar de abrirle una política general, la aplicación solo puede llamar a tres funciones `SECURITY DEFINER` con `search_path` fijo y sin acceso público: `list_companies()`, `register_company(...)` y `set_company_status(...)`. Devuelven o escriben datos de la empresa, nunca de sus cuentas ni de su información.
- `set_company_status` comprueba en la base de datos que la cuenta indicada es un Platform Admin y escribe el cambio y su registro de auditoría en la misma operación. La API toma esa cuenta del token, nunca de la petición.
- El registro de una empresa y su Company Admin inicial es una sola transacción en una sola conexión: la empresa se crea sin empresa actual y luego se activa su `app.tenant_id` solo dentro de la transacción (`set_config(..., true)`), de modo que la conexión vuelve al pool sin empresa. Un correo repetido lo detecta el índice único, que ve todas las empresas, y revierte todo.
- El Company Admin recibe una contraseña inicial definida por el Platform Admin y debe cambiarla antes de hacer cualquier otra cosa: hasta entonces la API solo permite consultar su cuenta y cambiar la contraseña.
- `audit_entries` guarda quién cambió qué y cuándo; el rol de la aplicación solo puede leer e insertar, y cada empresa solo ve las suyas.
- El identificador de una empresa no cambia nunca. Las zonas horarias son identificadores IANA, y la imagen de ejecución incluye `tzdata`.

## 3.3 Recuperación de contraseña

- `POST /auth/forgot-password` (anónimo) responde siempre 202 con el mismo cuerpo, exista o no la cuenta; no envía correo si la empresa está suspendida y un fallo de envío solo se registra. `POST /auth/reset-password` responde 204 o 400, con el mismo rechazo de enlace no válido o vencido sea cual sea la causa; con una contraseña inválida da el motivo y el enlace sigue sirviendo.
- El código del enlace es el de Identity para restablecer contraseñas, con un proveedor propio (`PasswordRecoveryTokenProvider`) de 1 hora y un solo uso, porque el sello de seguridad cambia al usarlo. Al restablecer se levanta el bloqueo temporal y termina la obligación de contraseña inicial.
- El correo es texto plano en el idioma por defecto de la empresa (español para el Platform Admin) y lo envía `IMailSender` (`Application`) con `SmtpMailSender` (MailKit, `Infrastructure`). El enlace se arma con `Web:BaseUrl`, nunca con la petición. La API no arranca sin `Mail:Host`, `Mail:From` y `Web:BaseUrl`.
- La web ofrece `/forgot-password` y `/reset-password`, anónimas y con formularios HTML y antiforgery; el código viaja en la dirección del enlace, por eso `/reset-password` responde `Referrer-Policy: no-referrer`.
- Riesgos aceptados: el tiempo de respuesta de `forgot-password` revela si la cuenta existe (envío síncrono), no hay límite de solicitudes, el envío usa STARTTLS si el servidor lo ofrece y sin autenticación (un relé real exigirá TLS obligatorio y credenciales), y un enlace pedido antes de suspender la empresa sigue sirviendo hasta que vence.

## 3.4 Invitación de usuarios

- El Company Admin invita con `POST /users/invitations` (`{ email, role }`, roles de empresa: `CompanyAdmin`, `Hr`, `Manager`, `Employee`). La cuenta se crea en su empresa, sin contraseña: «pendiente» es no tener contraseña, sin tabla ni migración nuevas, y una cuenta pendiente no puede iniciar sesión (mismo 401 que una credencial incorrecta). `GET /users` lista las cuentas de la empresa con su estado y `POST /users/{id}/invitation` reenvía con un enlace nuevo; los tres exigen la política `CompanyAdmin` y la empresa sale del usuario autenticado, con el filtro de EF Core y Row-Level Security.
- `POST /auth/accept-invitation` (anónimo) define la contraseña con el enlace y responde 204 o 400, con el mismo rechazo sea cual sea la causa (código falso, de recuperación, vencido, usado, correo desconocido o cuenta que ya tiene contraseña); con una contraseña inválida da el motivo y el enlace sigue sirviendo.
- El código es de un proveedor propio (`InvitationTokenProvider`, 7 días, propósito `AcceptInvitation`), distinto del de recuperación, así que un código no sirve en el otro flujo. Va ligado al sello de seguridad: definir la contraseña lo cambia, y gasta ese enlace y cualquier otro pendiente de la cuenta.
- Un correo que ya tiene cuenta, en esta empresa o en otra, da el mismo 409 («ya existe una cuenta con este correo»); Identity solo ve su empresa, así que el de otra empresa se detecta por la violación del índice único. Si el correo no sale, la cuenta queda pendiente y la API responde 502 para que el administrador reenvíe. La auditoría `account.invited` guarda el administrador, la cuenta invitada y su rol, no el correo.
- La web ofrece `/users` (solo Company Admin) y `/accept-invitation` (anónima, con `Referrer-Policy: no-referrer` por el código en la dirección). El enlace del correo se arma con `Web:BaseUrl`, como en la recuperación.
- Cada cuenta puede quedar vinculada a un empleado de su empresa (`accounts.employee_id`, nulo mientras no se sabe): el que tiene su correo como correo laboral, sin distinguir mayúsculas. El vínculo se hace una sola vez, al invitar si el empleado ya existe o al crear al empleado si la cuenta ya existe, y no cambia aunque después se edite el correo. La base lo protege con una clave foránea compuesta `(tenant_id, employee_id)`, que rechaza un empleado de otra empresa, y un índice único, que rechaza una segunda cuenta para el mismo empleado. Una migración vincula las cuentas anteriores por el mismo criterio (correo igual al correo laboral, sin repetir empleado); las que no coinciden con nadie quedan sin vínculo, y una cuenta sin vínculo no ve ningún empleado (lo usan el equipo del Manager y el perfil del Employee, que vienen a continuación).
- El Manager consulta a su equipo con `GET /team` (páginas de 20, por apellido y nombre) y `GET /team/{id}`, solo lectura y solo con la política `Manager`. El equipo es el empleado al que está vinculada su cuenta, si sigue activo, y todos los activos que le reportan directa o indirectamente; una cuenta sin vínculo tiene un equipo vacío. Cada miembro entrega nombre, correo laboral, cargo, departamento, jefe y fecha de ingreso (`TeamMemberResponse`, un tipo aparte para que ningún dato personal viaje por omisión). Pedir a alguien fuera del equipo, de otra empresa o inexistente responde el mismo 404. Para recorrer la jerarquía se leen en memoria solo el identificador y el jefe de los activos, que con 5.000 empleados tarda decenas de milisegundos; una consulta recursiva en la base tardaba unos 600 ms. Las rutas `/employees` siguen siendo solo de HR.
- La web ofrece al Manager `/team` («Mi equipo»), con la tabla de su equipo (nombre, correo laboral, cargo, departamento, jefe y fecha de ingreso), páginas de 20 y un aviso cuando no hay nadie; no enlaza a fichas ni a nada personal. El menú muestra a cada rol solo sus pantallas: el Manager, «Mi equipo»; HR, empleados, departamentos y cargos. Pantallas revisadas en Chrome con Compose, en español, con la cuenta de un Manager de demostración vinculada a su empleado: `/team` a 1920 y 390 px, sin desbordar la página.
- `GET /me` y `PUT /me` (solo rol Employee) devuelven y cambian el registro del empleado vinculado a la cuenta; la persona sale de la cuenta, nunca de la petición. `PUT` acepta solo teléfono, correo personal y dirección, con `version` obligatoria (409 si está desactualizada o si el empleado ya se fue, 400 si algo no es válido); cualquier otro campo se ignora. La auditoría guarda los nombres de los campos cambiados, sin valores. Una cuenta sin empleado recibe 404.
- La web ofrece al Employee `/me` («Mi perfil»): sus datos de solo lectura (nombre, documento, correo laboral, ingreso y jefe) y un formulario con teléfono, correo personal y dirección, que envía la versión. Avisa si la ficha cambió mientras tanto, nombra los campos inválidos, no muestra el formulario a quien ya se fue y explica que la cuenta no está vinculada cuando no hay empleado. Pantallas revisadas en Chrome con Compose, en español, con la cuenta de un Employee de demostración vinculada: `/me` a 1920 y 390 px, guardando un cambio real, sin desbordar la página.
- `GET /org-chart` (cualquier cuenta de Company Admin, HR, Manager o Employee, tenga o no empleado vinculado; el Platform Admin recibe 403) entrega a los empleados activos como lista plana (`OrgChartNodeResponse`: id, jefe, nombre, apellido y cargo, ordenada por apellido y nombre; nunca correo, documento, contacto ni fechas). Con 5.000 empleados responde en unos 90 ms. La web ofrece `/org-chart` («Organigrama»): arma el árbol con esa lista, con las raíces abiertas y el resto cerrado (`<details>` anidados, sin JavaScript), quien tiene un jefe ausente de la lista como raíz y un ciclo en los datos cortado sin colgar la página. La búsqueda (`?q=`) ignora mayúsculas y acentos, abre el camino hasta cada coincidencia, la marca, oculta las ramas sin coincidencia y avisa cuando nadie coincide. Con 5.000 empleados la página pesa unos 750 KB y responde en unos 150 ms. Pantallas revisadas en Chrome con Compose, en español: `/org-chart` y la búsqueda a 1920 px, y a 390 px con 5.000 empleados temporales (borrados después), sin desbordar la página. El dibujo de cajas y líneas y las fotos llegaron en la entrega 5B (abajo).
- Entrega 5B, foto y organigrama dibujado. La foto vive en la tabla `employee_photos` (clave `employee_id`, `tenant_id` con clave foránea compuesta a `employees`, filtro de consulta de EF Core, política RLS `tenant_isolation` y acceso de `corehr_app` solo a lo que usa), separada de `employees` para que las consultas de empleados no carguen bytes. Solo el Employee sube, cambia o quita su propia foto (`PUT`/`DELETE /me/photo`; HR no sube la de otros, supuesto registrado). La API lee hasta 500 KB + 1 byte, reconoce JPEG (`FFD8FF`) o PNG (`89504E470D0A1A0A`) por el contenido, nunca por el nombre ni el tipo declarado, rechaza SVG y responde 400 si no es imagen y 413 si pesa más; una constraint de la base repite tipo y tamaño. `GET /employees/{id}/photo` la entrega a cualquier cuenta de Company Admin, HR, Manager o Employee de la misma empresa, con `X-Content-Type-Options: nosniff`, `ETag` y 304, `Cache-Control: private, no-cache`; sin foto, de otra empresa o de un empleado dado de baja responde igual 404. La web la sirve en `/photos/{id}` con `Content-Security-Policy: default-src 'none'; sandbox` y recibe la subida en `POST /me/photo` con protección antifalsificación. `GET /me` y el organigrama informan solo `hasPhoto`, nunca los bytes; la auditoría registra `employee.photo_changed` y `employee.photo_removed` sin contenido. Sin foto se muestran las iniciales. El organigrama pasa a tarjetas (foto o iniciales, nombre y cargo) unidas por líneas CSS sobre los mismos `<details>` anidados, sin JavaScript; el dibujo se desplaza dentro de su propio marco y la búsqueda poda las ramas sin coincidencia. **La foto es dato personal**: la entrega de privacidad (NFR-04) debe incluirla en la exportación y en la anonimización. Pantallas revisadas en Chrome con Compose, en español: «Mi perfil» (iniciales, foto, archivo rechazado y foto quitada) a 1920 px y a 390 px, y `/org-chart` a 1920 px, la búsqueda a 1920 px y a 390 px el listado, sin desbordar la página.
- Riesgos aceptados: una cuenta pendiente también se activa con «olvidé mi contraseña» (da el mismo poder que la invitación a quien controla el buzón); no hay cancelación de invitaciones ni límite de envíos; y un enlace enviado antes de suspender la empresa puede definir la contraseña, aunque la cuenta no podrá iniciar sesión mientras dure la suspensión.

## 3.5 Administración de usuarios

- El Company Admin cambia el rol con `PUT /users/{id}/role` (`{ role }`, solo roles de empresa; 204) y desactiva con `POST /users/{id}/deactivation` (204). Una cuenta de otra empresa y una que no existe dan el mismo 404; una cuenta ya desactivada, 409. Pedir el rol que la cuenta ya tiene da 204 sin efectos ni auditoría.
- Desactivar es **definitivo**: la columna `deactivated_at` de `accounts` no tiene vuelta atrás en el MVP y el correo sigue ocupado, salvo que se anonimice a su empleado (ver 3.13). Se cierra cada puerta: el middleware de revalidación responde 401, el inicio de sesión da la misma respuesta que una credencial incorrecta, «olvidé mi contraseña» no envía correo, y recuperar, aceptar o reenviar la invitación se rechazan. Las pruebas desactivan por SQL sin tocar el sello para comprobar que cada puerta mira la columna por sí misma.
- La política `CompanyAdmin` lee el rol del **token**, así que cambiar el rol de una cuenta con contraseña y desactivar rotan el sello de seguridad: las sesiones terminan y el siguiente inicio de sesión ya trae el rol nuevo. Una cuenta pendiente no tiene sesiones, y se le conserva el sello para que sus enlaces de invitación sigan sirviendo. Si Identity no logra reemplazar el sello, el cambio se abandona y la API responde 500; nunca se confirma con las sesiones abiertas.
- Siempre queda al menos un Company Admin **activo** (rol `CompanyAdmin`, con contraseña, sin desactivar; una invitación pendiente no cuenta). La regla vale también para quien actúa sobre su propia cuenta y se comprueba dentro de una transacción que bloquea la fila de la empresa con `FOR UPDATE`, así que dos administradores que se degradan a la vez dejan uno. Si no se cumple, 409.
- La auditoría guarda `account.role_changed` (cuenta, rol anterior y nuevo) y `account.deactivated` (cuenta); nunca el correo.
- La web añade a `/users` un selector de rol y «Desactivar», que lleva a una pantalla de confirmación (`/users/{id}/deactivate`) con el correo y el aviso de que no se puede deshacer; solo el envío del formulario desactiva. Una cuenta desactivada se muestra sin acciones. Quien se desactiva o se degrada a sí mismo ve terminar su sesión en la siguiente petición.
- Riesgos aceptados: la desactivación es permanente y la persona no se puede volver a incorporar con el mismo correo; no se puede cancelar una invitación sin desactivar la cuenta; una carrera con la aceptación de una invitación puede dar 500 en vez de un conflicto limpio, sin dejar nada a medias; «olvidé mi contraseña» responde más rápido para una cuenta desactivada que para una activa (la misma diferencia de tiempos que ya tiene una cuenta inexistente); y la web distingue los conflictos de la API por el título del problema, con constantes compartidas en `Contracts`.

## 3.6 Departamentos

- HR administra los departamentos de su empresa por la API: `POST /departments` (`{ name, parentId }`, 201), `GET /departments` (lista plana, la web arma el árbol), `PUT /departments/{id}` (`{ name, parentId }`, 204; renombra y mueve en una sola petición) y `DELETE /departments/{id}` (204). Solo el rol HR tiene acceso, con una política `Hr` en la API y en la web: Company Admin, Manager, Employee y Platform Admin reciben 403 y sin sesión 401. Un departamento de otra empresa y uno que no existe dan el mismo 404; un padre de otra empresa o inexistente, el mismo 400.
- La jerarquía no tiene ciclos: la regla vive en `Domain` (`Hierarchy.WouldCreateCycle`, y `Department.MoveTo` lanza si se rompe) y mover un departamento bajo sí mismo o bajo un descendiente da 409. Mover y eliminar toman el bloqueo `FOR UPDATE` de la fila de la empresa, así que dos movimientos que se cruzan dejan una sola jerarquía válida.
- El nombre es único entre hermanos, sin distinguir mayúsculas, y lo garantiza el índice `ix_departments_sibling_name` sobre `(tenant_id, COALESCE(parent_id, id cero), lower(name))`: el `COALESCE` es necesario porque dos `NULL` nunca chocan en un índice único y los departamentos raíz quedarían sin protección. Solo esa violación se lee como «nombre repetido» (409); dos creaciones simultáneas dejan una. El nombre es obligatorio, se recorta y tiene hasta 100 caracteres.
- Un departamento con subdepartamentos no se elimina (409); la clave foránea `Restrict` lo respalda si un hijo se crea entre la comprobación y el borrado. Estos cambios no se auditan: NFR-03 no los pide.
- La web ofrece `/departments` (solo HR, entrada «Departamentos» del menú): el árbol anidado, un formulario por departamento para renombrarlo y moverlo (el selector de padre deja fuera al propio departamento y a sus descendientes, solo como ayuda: decide la API), y «Eliminar», que lleva a una confirmación (`/departments/{id}/delete`); solo su botón elimina. Cada rechazo de la API se explica con su motivo.
- Un departamento con empleados tampoco se elimina (ver 3.11). Riesgos aceptados: la lista no está paginada; crear un departamento no toma el bloqueo de la empresa, así que una carrera con mover o eliminar termina en un 400 o 409 limpio por la clave foránea y el índice; `lower(name)` sigue la collación de PostgreSQL para caracteres no ASCII; y los avisos de la pantalla viajan en parámetros de la dirección (un enlace manipulado puede mostrar un aviso falso), el mismo patrón de `/users`.

## 3.7 Aspecto de la web

- El aspecto se ordena solo con CSS propio (`wwwroot/app.css`) y marcado; no cambia rutas, formularios, políticas ni llamadas a la API. Los formularios son HTML estático con antiforgery, así que no se usan los componentes interactivos de MudBlazor (necesitan un circuito).
- Las tarjetas de formulario miden como máximo 40 rem y van centradas; las que contienen una tabla o el árbol llevan `wide-card` y ocupan todo el contenedor (`MaxWidth.Medium`). Las tablas usan `data-table` y las acciones de cada fila `row-actions`.
- A 600 px o menos el menú pasa a varias líneas (la barra deja de ser fija) y cada fila de tabla se apila en un bloque con el nombre de la columna (`data-label`); las tablas conservan sus `role` para los lectores de pantalla. Los roles se muestran traducidos con `RoleTexts.Display`, una sola función para todas las pantallas.
- Los botones que confirman algo irreversible llevan la clase `danger` (rojo) y los enlaces del contenido se subrayan.
- Pantallas revisadas en Chrome con la aplicación en Compose: a 1920 px, `/companies`, `/companies/new`, `/company`, `/users`, `/departments`, las confirmaciones de desactivar y de eliminar, y «no encontrada»; a 390 px reales (emulación móvil), esas mismas más `/account` y `/change-password`, sin desbordar la página ni superponer el menú. Idiomas: español; el inglés solo lo cubren las pruebas del HTML.
- Riesgos aceptados: las pruebas solo fijan el marcado, no el aspecto, que depende de la revisión en navegador; el selector de formulario mide unos 4 px menos que un campo de texto; el inicio de sesión y «olvidé mi contraseña» no se volvieron a revisar en esta pasada; y un `MudPaper` anidado dentro de una tarjeta ancha heredaría el tope de 40 rem (hoy ninguna pantalla lo hace).

## 3.8 Cargos

- HR administra los cargos de su empresa por la API: `POST /positions` (`{ name }`, 201), `GET /positions` (ordenada por nombre), `PUT /positions/{id}` (`{ name }`, 204) y `DELETE /positions/{id}` (204). Solo el rol HR tiene acceso, con la misma política `Hr` de departamentos. Un cargo de otra empresa y uno que no existe dan el mismo 404.
- Es una lista plana: un cargo solo tiene nombre. El nombre es único por empresa sin distinguir mayúsculas y lo garantiza el índice `ix_positions_name` sobre `(tenant_id, lower(name))`; dos creaciones simultáneas dejan una. No se toma el bloqueo de la empresa: si un cargo se elimina mientras se modifica, la respuesta es 404.
- Los nombres de cargos y de departamentos comparten reglas (`TextInput`, en `Domain`): obligatorios, recortados, de hasta 100 caracteres, sin caracteres de control ni puntos de código que no son caracteres (como U+FFFE) y guardados en forma Unicode compuesta (NFC), para que dos formas de escribir una tilde sean el mismo nombre.
- La web ofrece `/positions` (solo HR, entrada «Cargos» del menú): un formulario para crear, otro por fila para renombrar y «Eliminar», que lleva a una confirmación (`/positions/{id}/delete`).
- Los datos demo cargan cuatro departamentos (dos raíces con un subdepartamento cada una) y cuatro cargos por empresa. Los departamentos se cargan solo si la empresa no tiene ninguno, para que moverlos o renombrarlos no genere copias; los cargos se buscan por nombre.
- Pantallas revisadas en Chrome con la aplicación en Compose, en español, a 1920 y 390 px: `/positions` (lista y avisos), la confirmación de eliminar y `/departments` con el aviso de nombre inválido.
- Un cargo en uso no se elimina (ver 3.11). Riesgos aceptados: la lista no está paginada; los avisos viajan en parámetros de la dirección; renombrar o eliminar un cargo demo hace que el siguiente arranque vuelva a crear el original; los nombres de departamentos guardados antes de la normalización no se convierten.

## 3.9 Pruebas de extremo a extremo

`tests/CoreHr.E2E.Tests` usa Playwright (Chromium) contra la aplicación levantada con Compose. Cómo ejecutarlas está en el `README.md`.

- Cubren: inicio y cierre de sesión; invitación y aceptación leyendo el correo en Mailpit; crear, renombrar y eliminar departamentos y cargos; registrar, buscar y editar un empleado, con el rechazo de un correo repetido; descargar la plantilla e importar un CSV, primero con un error y después corregido; descargar los datos de un empleado, darlo de baja y anonimizarlo, comprobando que el archivo ya no tiene su nombre, su documento ni su correo laboral; y que a 390 px no haya desplazamiento horizontal en el ingreso, la aceptación de invitación, la cuenta, los usuarios, los departamentos, los cargos y sus confirmaciones de eliminación, las tres pantallas de empleados y la confirmación de anonimizar.
- Sin `E2E_BASE_URL` quedan omitidas, así que `dotnet test` funciona con la aplicación apagada.
- Cada ejecución usa correos y nombres nuevos, y su propia cuenta HR invitada.
- En la integración continua corren en el job `e2e`, que al fallar publica las capturas y los registros de Compose.
- Cada entrega agrega sus recorridos.
- Límites: no cubren la recuperación de contraseña, la administración de empresas ni la desactivación de usuarios; solo usan una empresa demo, Chromium y la interfaz en español (el navegador se fija en `es-CO`); no juzgan el aspecto, que se sigue revisando a mano; y dejan cuentas y empleados ficticios en la base donde corren.

## 3.10 Tipos de documento de identidad

- Cada empresa tiene su lista (`identity_document_types`, con filtro de consulta y Row-Level Security). Empieza con documento nacional de identidad y pasaporte en su idioma por defecto: los crean el registro de empresas y los datos demo, y una migración los agregó a las empresas que ya existían. Cambiar después el idioma de la empresa no los renombra.
- API: `GET /identity-document-types` (Company Admin y HR), `POST` (`{ name }`, 201), `PUT /identity-document-types/{id}` (204) y `DELETE` (204), estos tres solo del Company Admin. Un tipo de otra empresa y uno que no existe dan el mismo 404.
- El nombre sigue las reglas de cargos y departamentos y es único por empresa sin distinguir mayúsculas (`ix_identity_document_types_name`).
- Crear, renombrar y eliminar quedan en `audit_entries`, que gana la columna opcional `subject_id` para saber qué registro cambió. Renombrar y eliminar bloquean la fila, para que el nombre anterior registrado sea el que se reemplaza. Guardar el mismo nombre no registra nada.
- La web ofrece `/company/document-types` (solo Company Admin), enlazada desde la configuración de la empresa, con confirmación antes de eliminar.
- Pantallas revisadas en Chrome con la aplicación en Compose, en español: a 1920 y 390 px, `/company`, `/company/document-types`, el aviso de nombre inválido y la confirmación de eliminar.
- Un tipo en uso por algún empleado no se elimina (ver 3.11).

## 3.11 Empleados

- HR administra los empleados de su empresa por la API: `POST /employees` (201), `GET /employees/{id}`, `PUT /employees/{id}` (204) y `GET /employees` con los filtros opcionales `name`, `departmentId`, `positionId` y `page`. Solo el rol HR tiene acceso. Un empleado de otra empresa y uno que no existe dan el mismo 404.
- Datos obligatorios: nombre, apellido, tipo y número de documento, correo laboral, fecha de ingreso (fecha de calendario, puede ser futura), cargo y departamento. Opcionales: teléfono, correo personal y dirección. Las reglas viven en `Domain`; el 400 enumera los campos inválidos, y un cargo, departamento o tipo de otra empresa responde igual que uno inexistente.
- La base garantiza la unicidad por empresa del documento (tipo y número) y del correo laboral, sin distinguir mayúsculas (409). Las claves foráneas incluyen `tenant_id` y usan `ON DELETE RESTRICT`: no se elimina un departamento, un cargo ni un tipo de documento en uso (409), tampoco si el alta ocurre a la vez.
- Cada empleado tiene una versión que aumenta con cada cambio. La consulta la entrega y la edición la exige: sin ella responde 400, y si el empleado cambió desde entonces responde 409 sin modificar ni auditar nada. Cambiar el correo laboral de alguien sube además la versión de sus reportes directos, porque un formulario abierto todavía nombra al jefe con el correo anterior. La web avisa, conserva lo escrito y ofrece abrir los datos actuales.
- Cada empleado puede tener un jefe directo de su empresa, que se indica con su correo laboral (`managerEmail`; vacío lo quita). La consulta entrega su correo y su nombre. Un correo desconocido o de otra empresa responde igual (400, campo `manager`). Ser el propio jefe o depender de alguien que depende de uno da 409: la regla vive en `Domain` (`Hierarchy`) y el alta y la edición bloquean la fila de la empresa (`FOR NO KEY UPDATE`), así que dos asignaciones cruzadas no forman un ciclo. La base rechaza además un jefe de otra empresa o el propio empleado.
- Cada cambio de cargo, departamento o jefe queda en el historial (`employee_assignments`) con su fecha de vigencia (`effectiveFrom`; sin ella, hoy en la zona horaria de la empresa). La fecha no puede ser futura ni anterior a la última entrada; si es la misma, la reemplaza, y conserva el nombre del cargo o departamento que no cambia. Si la empresa mueve su zona horaria hacia el oeste y la última entrada queda en «mañana», se admite esa fecha. La primera entrada sigue a la fecha de ingreso. La historia guarda el nombre del cargo y la ruta del departamento de ese momento, así que renombrarlos o eliminarlos no la altera. `GET /employees/{id}/history` (solo HR) la entrega de la más reciente a la más antigua y la edición en la web la muestra.
- La baja (`POST /employees/{id}/termination`, 204, solo HR) pide fecha, motivo (`resignation`, `dismissal`, `contract_end`, `retirement`, `death` u `other`) y la versión consultada; si el empleado tiene reportes directos exige además `newManagerEmail`, y todos pasan a esa persona con la fecha de la baja (una entrada de historial cada uno). Quien se va queda con `terminated_on`, sin cargo, departamento ni jefe (la base exige uno de los dos estados), y no se edita ni puede ser jefe (409). La baja vive en `employee_terminations` (una abierta por empleado) y la auditoría registra la fecha, nunca el motivo. `GET /employees?status=terminated` lista a quienes se fueron (por omisión, activos) y `GET /employees/{id}/history` entrega la baja como entrada `kind: "termination"` con su `reason`, antes de las asignaciones del mismo día.
- La web ofrece la baja en `/employees/{id}/terminate`, con la fecha de hoy propuesta, el motivo, el correo del nuevo jefe y una confirmación; un rechazo se explica y conserva lo escrito. La ficha de quien se fue no muestra el formulario, solo la fecha y el historial con la baja, y la lista tiene el filtro «Estado». Pantallas revisadas en Chrome con Compose a 1920 y 390 px: lista de activos y de bajas, ficha activa y de baja, y la baja.
- El reingreso (`POST /employees/{id}/rehire`, 204, solo HR) pide fecha (desde la baja hasta hoy), cargo, departamento, jefe opcional y la versión. El empleado vuelve a estar activo, conserva su fecha de ingreso y el historial agrega la entrada del reingreso aunque la situación sea la de antes; la baja se cierra con la fecha de reingreso. Un reingreso con la fecha de la baja la anula: la baja se borra de `employee_terminations` (la migración concede `DELETE` a `corehr_app` solo por esto) y la situación indicada se registra como un cambio de ese día. Los reportes reasignados no vuelven. Las correcciones del historial no miran más atrás del último reingreso, y la fecha de ingreso no puede pasar de la primera baja. La auditoría registra `employee.rehired` o `employee.termination_annulled` con la fecha, nunca el motivo.
- La web ofrece el reingreso en `/employees/{id}/rehire`, enlazado desde la ficha de quien se fue: fecha de hoy propuesta, cargo, departamento, correo del jefe opcional y una confirmación. Explica que con la fecha de la baja esta se anula y que los reportes reasignados no vuelven; un rechazo se explica y conserva lo escrito, y quien no se fue no ve el formulario. Al terminar, la lista avisa «El empleado fue reingresado». Pantallas revisadas en Chrome con Compose, en español: el reingreso a 1920 px (y su confirmación, que anuló una baja del mismo día) y a 390 px, y la ficha de quien se fue con su historial a 390 px, sin desbordar la página.
- Riesgos aceptados de la baja: un `newManagerEmail` sobre un empleado sin reportes se ignora; el nuevo jefe puede haber ingresado después de la fecha de baja; combinar «De baja» con departamento o cargo da siempre una lista vacía; y la migración no se puede deshacer (`Down`) si ya hay alguien de baja.
- La auditoría guarda el empleado y el campo cambiado. De nombre, documento, correos, teléfono y dirección no guarda valores, porque el registro no se puede modificar y esos datos deben poder anonimizarse.
- La búsqueda pagina de a 20 y ordena por apellido y nombre en orden alfabético español (colación `es-x-icu`, la misma de las listas de departamentos, cargos y tipos). El nombre se busca sin distinguir mayúsculas ni tildes en la columna `search_name`, que mantiene el dominio.
- La web ofrece `/employees`, `/employees/new` y `/employees/{id}/edit` (solo HR). Los formularios envían por POST y, ante un rechazo, se vuelven a mostrar con lo escrito, sin poner datos personales en la dirección. Los departamentos se muestran con su ruta («Operaciones / Bodega»), porque el nombre solo es único entre hermanos.
- Los datos demo cargan 18 empleados ficticios por empresa, repartidos en sus departamentos, cargos y tipos y en tres niveles de jefatura (una persona, cuatro que le reportan y trece que reportan a esas cuatro), con su entrada inicial de historial, solo si la empresa no tiene ninguno.
- Riesgos aceptados: el filtro por nombre viaja en la dirección; el filtro por departamento no incluye sus subdepartamentos; la búsqueda por nombre recorre los empleados de la empresa (45 ms medidos con 5.000); no se pueden eliminar empleados; el historial muestra el nombre actual del jefe, no el de aquel momento; un empleado creado por una versión anterior de la API después de la migración quedaría sin historial y editar su asignación daría 500 (la v1 es local y no conviven dos versiones); y los datos demo cargados antes de la jerarquía no reciben jefes (en local se recrean con `docker compose down -v`).

## 3.12 Importación de empleados desde CSV

- HR descarga la plantilla (`GET /employees/import/template`) y sube el archivo como cuerpo de `POST /employees/import`, que responde 200 con la cantidad importada. Solo el rol HR tiene acceso, y la empresa sale de la cuenta, nunca del archivo.
- Es todo o nada, en una sola transacción que bloquea la empresa. Si una fila falla, la respuesta es 400 con todos los errores (fila, columna y un código de motivo) y no se crea nada ni se audita. La respuesta no repite el contenido de las celdas. Un archivo que no se puede leer (encabezados incorrectos, texto que no es UTF-8, filas mal formadas, ninguna fila o demasiadas) también da 400, sin lista de errores; y si las filas son válidas pero algo cambió en la base en el mismo momento, responde 409.
- Cada fila pasa las reglas del alta individual y deja su historial inicial y su entrada de auditoría. El archivo no se guarda.
- Cargo, departamento y tipo de documento se indican por nombre, sin distinguir mayúsculas ni tildes; si dos solo difieren en tildes, gana el escrito igual. Un nombre de departamento que corresponde a más de uno es un error de la fila.
- El jefe se indica por su correo laboral y puede venir en el mismo archivo, en cualquier orden; se rechazan las líneas de reporte circulares.
- El archivo es CSV en UTF-8 (con o sin BOM), separado por comas, de hasta 1 MB (413) y 1.000 filas. El lector es propio y vive en `Infrastructure`.
- La web ofrece `/employees/import`. Usa su propio cliente de la API con 60 segundos de espera; si no llega respuesta, pide revisar la lista antes de volver a subir, porque la importación pudo haberse hecho. Una carga que excede con holgura el límite se devuelve antes de leerla.
- Pantallas revisadas en Chrome con Compose, en español: `/employees/import` a 1920 px (formulario y tabla de errores) y a 390 px (tabla de errores sin desbordar la página, importación correcta y archivo demasiado grande).
- Riesgos aceptados: recargar la página después de importar vuelve a enviar el archivo, que se rechaza por duplicado sin crear nada; los textos se guardan tal cual, aunque empiecen como una fórmula de hoja de cálculo (no hay exportación a hoja de cálculo); mientras dura, la importación bloquea la fila de la empresa, así que esperan los cambios que también la bloquean, como los de empleados, departamentos y usuarios; y no actualiza empleados existentes ni importa bajas, historial anterior o fotos.

## 3.13 Privacidad de los datos personales

NFR-04 toma GDPR como referencia. El cumplimiento legal por mercado se revisa por separado.

- **Exportación.** HR descarga los datos de cualquier empleado de su empresa (`GET /employees/{id}/data-export`), y cada cuenta con un empleado vinculado descarga los suyos (`GET /me/data-export`), sea cual sea su rol. El enlace «Descargar mis datos» está en el menú de toda cuenta de empresa, para que quien se vincule con la sesión abierta lo vea sin volver a entrar; si la cuenta no tiene ficha, la pantalla de la cuenta lo explica. Es un archivo JSON generado al momento, que no se guarda en el servidor: datos del empleado, cargo, departamento, jefe, historial, bajas, foto en base64 y sus cuentas (correo, rol y estado, sin contraseñas ni sellos). Cada descarga queda en la auditoría (`employee.data_exported`).
- **Anonimización.** `POST /employees/{id}/anonymization` (204, solo HR, con la versión consultada) solo se aplica a quien dejó la empresa y no se puede deshacer. La fila no se elimina, así el historial y la auditoría siguen válidos: el nombre pasa a uno genérico en el idioma de la empresa, el documento y el correo laboral a valores únicos que no identifican a nadie (el correo, en el dominio reservado `anonymized.invalid`), y se borran teléfono, correo personal, dirección y foto. Quedan las fechas, el motivo de la baja y el historial. Los datos que tenía quedan libres para otra persona.
- **Cuentas.** Son las vinculadas al empleado y las que no tienen empleado y usan su correo laboral. Se desactivan las que no lo estén, incluidas las invitaciones pendientes, y todas pierden el correo y la contraseña. Si alguna sin desactivar es de HR o Company Admin, se rechaza todo (409): anonimizar no le da a HR poder sobre esas cuentas.
- **Simultaneidad.** Todo ocurre en una transacción que toma, en este orden, el bloqueo de la foto del empleado, la empresa (`FOR NO KEY UPDATE`) y la fila del empleado; la subida de foto y la invitación respetan esos bloqueos, así que no dejan datos de la persona después.
- Un anonimizado tiene `anonymized_at`, no se edita ni se reingresa, y su ficha lo dice.
- La web pide la descarga a la API con el token de la sesión y la entrega como adjunto con `Cache-Control: no-store`. La confirmación está en `/employees/{id}/anonymize`.
- Pantallas revisadas en Chrome con Compose, en español, a 1920 y 390 px: el menú, la ficha activa y la de baja, el aviso de descarga fallida, la confirmación de anonimizar, la ficha del anonimizado y su reingreso.
- Riesgos aceptados: una cuenta sin vincular que conserve un correo laboral anterior de la persona no se exporta ni se anonimiza; el motivo y las fechas podrían permitir deducir de quién se trata en una empresa muy pequeña; quedan copias fuera del sistema (archivos descargados, correos enviados y copias de la base); «Descargar mis datos» aparece recién al volver a iniciar sesión si la cuenta se vincula con la sesión abierta; y no hay anonimización automática por plazo de retención.

## 3.14 Noticias de la empresa

- **Datos.** `news_items` (título, texto, fechas y `version`) y `news_images` (clave `news_id`, tipo y bytes), ambas con `tenant_id`, clave foránea compuesta, filtro de consulta de EF Core, política RLS `tenant_isolation` y acceso de `corehr_app` solo a lo que usa. La imagen vive aparte para que las listas no carguen bytes; una constraint de la base repite el tipo (PNG o JPEG) y el tamaño (1 byte a 1 MB).
- **API.** `GET /news` (páginas de 20, la más nueva primero, con el comienzo del texto y si hay imagen), `GET /news/{id}`, `GET /news/{id}/image` (`nosniff`, `ETag` y 304, `Cache-Control: private, no-cache`) para Company Admin, HR, Manager y Employee. `POST /news`, `PUT /news/{id}` (con `version`; 409 si cambió), `DELETE /news/{id}`, `PUT` y `DELETE /news/{id}/image` solo para el Company Admin. El Platform Admin recibe 403, quien no inició sesión 401, y una noticia de otra empresa 404 como si no existiera. La empresa sale siempre de la cuenta autenticada.
- **Imagen.** La API reconoce JPEG o PNG por el contenido, con la pieza compartida con la foto del empleado (`ImageFile`) y su propio tope de 1 MB: 400 si no es imagen o está vacía, 413 si pesa más. Eliminar la noticia borra la imagen.
- **Texto.** Se trata como texto plano. La web lo parte en trozos (`NewsText`) y solo las direcciones `http://` y `https://` se vuelven enlaces, con `target="_blank"` y `rel="noopener noreferrer nofollow"`; nada se interpreta como HTML ni se enlaza otro esquema (`javascript:`). El navegador cuenta cada salto de línea como un carácter y lo envía como dos, así que la web los guarda como uno para que el límite de 5.000 sea el mismo en los dos lados.
- **Web.** `/news` (lista), `/news/{id}` (lectura), y solo para el Company Admin `/news/new`, `/news/{id}/edit` y `/news/{id}/delete` (confirmación). Crear y editar son un formulario multipart que la propia página lee, de modo que un rechazo vuelve a mostrar lo escrito con la explicación; eliminar lo recibe un endpoint con protección antifalsificación. La imagen la sirve la web en `/news/{id}/image` con la sesión, con `Content-Security-Policy: default-src 'none'; sandbox`. Los límites que la web comprueba antes de enviar están en `NewsLimits` (Contracts), y una prueba los ata a los de Domain.
- **Guardado en dos pasos.** Primero el texto y después la imagen, porque son dos llamadas a la API. Si la imagen falla, el texto ya está guardado y la web lleva a su edición con la explicación (imagen no admitida, de más de 1 MB o servicio no disponible); si la noticia desapareció entre los dos pasos, lleva a la lista y lo dice. Una edición con la versión vieja se rechaza y se conserva lo escrito.
- **Auditoría.** `news.created`, `news.edited` y `news.deleted` guardan quién y cuándo, nunca el título ni el texto.
- **Datos demo.** Cada empresa demo recibe 3 noticias, en el idioma de la empresa: una con imagen, otra con un enlace `https://` y otra solo de texto. Las imágenes son PNG que dibuja el código (`DemoNewsImage`), sin archivos binarios. Solo se cargan en una empresa sin noticias, bajo el bloqueo de la fila de la empresa como los empleados, así que arranques simultáneos no duplican nada y lo que el administrador editó o eliminó no se toca.
- Pantallas revisadas en Chrome con Compose, a 1920 y 390 px: publicar con imagen, la lista, la lectura, la edición con una imagen rechazada, la confirmación de eliminar y las noticias demo de Harbor. La suite de extremo a extremo recorre publicar, leer como Employee a 390 px, editar y eliminar, y la lista y el formulario de publicar a 390 px.
- Riesgos aceptados: si el administrador elimina todas las noticias de una empresa demo, el siguiente arranque con la carga habilitada las vuelve a crear (la regla es «solo en una empresa sin noticias»); eliminar no se puede deshacer; el texto puede traer enlaces a sitios externos que el sistema no verifica; y no hay borradores, programación, formato enriquecido ni registro de quién leyó cada noticia.

## 4. Contenedores

Todo se ejecuta en Docker y se inicia con un único archivo de Docker Compose.

| Servicio | Contenido |
|---|---|
| `web` | Blazor Web App |
| `api` | API de ASP.NET Core |
| `db` | PostgreSQL con volumen persistente |
| `migrations` | Tarea de una sola ejecución que aplica las migraciones con su rol |
| `mail` | Mailpit: captura los correos de invitación y recuperación sin enviarlos (solo desarrollo) |
| `certs` | Tarea de una sola ejecución que genera el certificado de desarrollo |

La configuración y los secretos vienen de variables de entorno y nunca se versionan. La v1 apunta solo al entorno local; el despliegue a producción está fuera de alcance por ahora. Por eso el correo va al capturador local y HTTPS (NFR-02) usa un certificado de desarrollo.

El certificado es autofirmado y lo comparten la API y la web: la web llama a la API por HTTPS y confía en él. Solo la web, la API y Mailpit publican puertos, y únicamente en `127.0.0.1`.

## 5. Herramientas

- Modo de renderizado de Blazor: Interactive Server, para que los tokens de la API queden en el servidor.
- Pruebas: xUnit, con Testcontainers para PostgreSQL y Playwright para las de extremo a extremo.
- Documentación de la API: OpenAPI.
- Especificaciones: OpenSpec (`openspec/`).

## 6. Calidad del código

La solución sigue Clean Architecture (sección 2) y Clean Code.

- Los nombres expresan la intención de negocio.
- Las clases y los métodos tienen una sola responsabilidad.
- Las reglas de negocio viven en Domain y Application, nunca en endpoints, interfaz o persistencia.
- Se agregan abstracciones solo cuando hay una necesidad real.
- Se desarrolla con TDD: primero una prueba que falla, luego el código y después la refactorización. Toda regla de negocio está cubierta.
- Configuración compartida de analizadores y formato (`.editorconfig`, tipos de referencia anulables, advertencias como errores).

## 7. Orden de entregas

1. Estructura de la solución, base de datos y aislamiento entre empresas
2. Empresas, usuarios y autenticación (2A inicio de sesión, 2B-1 administración de empresas por la API y sus pantallas, 2B-2 usuarios), con datos iniciales del Platform Admin y dos empresas demo con sus Company Admins. Las empresas demo se pueden cargar en cualquier entorno, incluido producción, cuando la configuración lo habilita; la carga se puede repetir sin duplicar datos, usa solo datos ficticios y en desarrollo usa las contraseñas ficticias de `appsettings.Development.json`; en cualquier otro entorno las toma de variables de entorno y rechaza las públicas. Las migraciones no cargan datos.
3. Departamentos y cargos
4. Empleados, jefes e historial
5. Organigrama (5A árbol en lista, 5B foto del empleado y organigrama dibujado)
6. Importación desde CSV
7. Privacidad de los datos personales (exportación y anonimización)
8. Noticias de la empresa (el Company Admin las publica; todas las cuentas de la empresa las leen)

Los datos demo crecen con las entregas: empresas y Company Admins (2), departamentos y cargos (3), empleados con sus jefes e historial (4) y noticias (8); el organigrama (5) usa los de empleados. Cada empresa demo tiene entre 15 y 25 empleados en tres niveles jerárquicos, y las dos son distintas para que se note el aislamiento. Todos los datos demo son ficticios.

Los requerimientos de auditoría, localización y privacidad se aplican desde la primera parte que los toque.
