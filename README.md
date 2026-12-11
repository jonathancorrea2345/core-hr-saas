# Core HR SaaS

Sistema de recursos humanos multiempresa (multi-tenant): cada empresa administra sus empleados, su estructura organizacional y su organigrama. Disponible en español e inglés.

> **Estado: en desarrollo.** Ya se puede iniciar sesión, recuperar la contraseña, administrar empresas y usuarios, por la API y por la web; también los tipos de documento, los departamentos, los cargos y los empleados, con su jefe y su historial; también se puede dar de baja a un empleado y reingresarlo; cada Manager ve a su equipo y cada Employee edita su contacto; cualquier cuenta de la empresa ve el organigrama dibujado y busca a una persona, y cada Employee puede subir su foto; HR puede importar empleados desde un archivo CSV; cada persona puede descargar sus datos personales, y HR puede descargar los de cualquier empleado y anonimizar a quien se fue. No almacene datos reales.

## Avance

Entrega 1, base del proyecto (completada):

| Tarea | Estado |
|---|---|
| Estructura de la solución y pruebas de dependencias entre capas | Completada |
| Esquema de base de datos, migración y roles | Completada |
| Aislamiento entre empresas (filtros de consulta y Row-Level Security) | Completada |
| Estado de la API y página web de estado | Completada |
| Entorno con Docker Compose | Completada |
| Integración continua | Completada |

Entrega 2, empresas, usuarios y autenticación (completada):

| Tarea | Estado |
|---|---|
| 2A. Aislamiento de `companies` (filtros de consulta y Row-Level Security) | Completada |
| 2A. Cuentas con ASP.NET Core Identity e inicio de sesión con bloqueo temporal | Completada |
| 2A. Datos de demostración y páginas de inicio y cierre de sesión en la web | Completada |
| 2B-1. Administración de empresas por la API: el Platform Admin registra, lista, suspende y reactiva (`POST\|GET /companies`) | Completada |
| 2B-1. Configuración de la empresa (`GET\|PUT /company`) y registro de auditoría inalterable | Completada |
| 2B-1. Revalidación de la cuenta y su empresa en cada petición, y cambio de la contraseña inicial (`POST /auth/change-password`) | Completada |
| 2B-1. Pantallas de empresas (`/companies`, `/companies/new`, `/company`) y de cambio de contraseña (`/change-password`) | Completada |
| 2B-2. Recuperación de contraseña (`/forgot-password`, `/reset-password`) | Completada |
| 2B-2. Invitación de usuarios con enlace de un solo uso (`POST /users/invitations`, `/accept-invitation`) | Completada |
| 2B-2. Lista de cuentas, cambio de rol y desactivación definitiva, con al menos un Company Admin activo (`/users`) | Completada |

Entrega 3, departamentos y cargos (completada):

| Tarea | Estado |
|---|---|
| Departamentos: jerarquía sin ciclos y nombre único entre hermanos, por la API (`/departments`) | Completada |
| Pantalla de departamentos (`/departments`) | Completada |
| Cargos: nombre único por empresa, por la API (`/positions`) y en la web | Completada |
| Datos de demostración de departamentos y cargos | Completada |

Entrega 4, empleados (completada):

| Tarea | Estado |
|---|---|
| 4A. Tipos de documento de identidad por empresa (`/company/document-types`) | Completada |
| 4A. Alta, consulta, edición y búsqueda de empleados, por la API (`/employees`) y en la web | Completada |
| 4A. Datos de demostración de empleados | Completada |
| 4B. Jefes directos sin ciclos y rechazo de ediciones sobre datos desactualizados | Completada |
| 4B. Historial de cargo, departamento y jefe con fecha de vigencia (`GET /employees/{id}/history`) | Completada |
| 4B. Jerarquía de tres niveles en los datos de demostración | Completada |
| 4C. Baja con motivo y reasignación de reportes (`POST /employees/{id}/termination`), filtro por estado y pantalla de baja | Completada |
| 4C. Reingreso, con anulación de la baja del mismo día (`POST /employees/{id}/rehire`), historial por períodos y pantalla de reingreso | Completada |
| 4D. Acceso a los empleados según el rol: cuentas vinculadas a su empleado, equipo del Manager (`GET /team`, «Mi equipo») y perfil del Employee (`GET`/`PUT /me`, «Mi perfil») | Completada |

Entrega 5, organigrama (completada):

| Tarea | Estado |
|---|---|
| `GET /org-chart`: empleados activos con su jefe, nombre y cargo, para cualquier cuenta de la empresa | Completada |
| Pantalla «Organigrama» (`/org-chart`): lista en árbol con ramas que se abren y se cierran y búsqueda por nombre | Completada |

Entrega 5B, foto del empleado y organigrama dibujado (completada):

| Tarea | Estado |
|---|---|
| Foto propia: `PUT`/`DELETE /me/photo` (JPEG o PNG de hasta 500 KB, validada por contenido, guardada en la base) y `GET /employees/{id}/photo` para toda la empresa | Completada |
| «Mi perfil» con foto o iniciales, y organigrama dibujado con tarjetas unidas por líneas, fotos o iniciales, ramas que se abren y se cierran y búsqueda que poda | Completada |

Entrega 6, importación desde CSV (completada):

| Tarea | Estado |
|---|---|
| Importación todo o nada por la API (`POST /employees/import`) con errores por fila, y plantilla (`GET /employees/import/template`) | Completada |
| Pantalla «Importar empleados» (`/employees/import`), en español e inglés | Completada |

Entrega 7, privacidad de los datos personales, NFR-04 (completada):

| Tarea | Estado |
|---|---|
| Descarga de los datos personales, por HR (`GET /employees/{id}/data-export`) o por la propia persona (`GET /me/data-export`), y en la web | Completada |
| Anonimización irreversible de quien dejó la empresa (`POST /employees/{id}/anonymization`), con su pantalla de confirmación | Completada |

Entrega 8, noticias de la empresa (completada):

| Tarea | Estado |
|---|---|
| Noticias por la API (`GET\|POST /news`, `GET\|PUT\|DELETE /news/{id}`) con auditoría sin contenido y aislamiento por empresa | Completada |
| Imagen de la noticia (`GET\|PUT\|DELETE /news/{id}/image`), JPEG o PNG de hasta 1 MB verificada por su contenido | Completada |
| Pantallas de noticias (`/news`) con lista, lectura, enlaces y, para el Company Admin, publicar, editar y eliminar, en español e inglés | Completada |
| Noticias de demostración y recorrido de extremo a extremo | Completada |

## Tecnología

- .NET 10: API con ASP.NET Core y aplicación web con Blazor
- PostgreSQL con Entity Framework Core
- Clean Architecture y TDD con xUnit y Testcontainers

Entorno local con Docker Compose y Mailpit. Cuentas con ASP.NET Core Identity.

## Requisitos

- SDK de .NET 10.0.404 o una versión posterior de la línea 10.0
- Docker en ejecución (las pruebas de integración inician PostgreSQL)
- Visual Studio 2026, si usa Visual Studio; la versión 2022 no admite .NET 10

## Compilación y pruebas

```bash
git clone https://github.com/jonathancorrea2345/core-hr-saas.git
cd core-hr-saas
dotnet build
dotnet test
```

### Pruebas de extremo a extremo

Usan un navegador real contra la aplicación levantada (ver «Ejecutar el sistema») y quedan omitidas en `dotnet test` mientras no se indique `E2E_BASE_URL`. Chromium se instala una vez, y otra vez si se actualiza Playwright:

```bash
dotnet build
powershell -NoProfile -File tests/CoreHr.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium
E2E_BASE_URL=https://localhost:7255 dotnet test tests/CoreHr.E2E.Tests
```

En Linux o macOS use `pwsh` (PowerShell 7) en lugar de `powershell`. Si Windows responde que la ejecución de scripts está deshabilitada, permita los scripts locales para su usuario con `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned` (en un equipo administrado, consulte antes la política de su organización).

La última línea usa la sintaxis de Bash; en PowerShell, ejecute antes `$env:E2E_BASE_URL = "https://localhost:7255"`. Los correos se leen de Mailpit en `http://127.0.0.1:8025` (se cambia con `E2E_MAIL_URL`). Cada ejecución deja en la base local varias cuentas ficticias y catorce empleados nuevos, y las caminatas de los roles y del organigrama invitan además a un Manager y a dos Employees.

## Ejecutar el sistema

Solo necesita Docker.

```bash
cp .env.example .env              # y cambie las contraseñas
docker compose up -d --build
```

| Servicio | Dirección |
|---|---|
| Web | https://localhost:7255 |
| Estado de la API | https://localhost:7008/health |
| Correo de prueba (Mailpit) | http://localhost:8025 |

- El certificado es autofirmado y solo para desarrollo: el navegador mostrará una advertencia.
- `docker compose down` detiene el sistema y conserva los datos; `docker compose down -v` los borra.
- Las contraseñas de la base se fijan al crear el volumen. Si las cambia en `.env` después, debe borrar los datos con `docker compose down -v`.
- La base de datos no se publica fuera de Docker.
- Use contraseñas solo con letras y números: otros caracteres (`;`, comillas, `$`, `#`) rompen la configuración.
- El certificado dura un año. Para que la API y la web tomen uno renovado, ejecute `docker compose up -d --force-recreate`.

### Datos de demostración

Al iniciar, la API carga dos empresas ficticias con sus cuentas, departamentos, cargos y 18 empleados cada una, en tres niveles de jefatura y con su entrada inicial de historial, y 3 noticias (una con imagen y otra con un enlace), sin duplicar nada si se repite. Los empleados y las noticias solo se cargan en una empresa que no tiene ninguno: una base local anterior a la jerarquía se recrea con `docker compose down -v`. Las contraseñas son públicas y están en `src/CoreHr.Api/appsettings.Development.json`: solo sirven con datos ficticios.

| Cuenta | Correo | Contraseña |
|---|---|---|
| Platform Admin | `platform@corehr.example` | `Demo-Platform-2026!` |
| Company Admin de Andina Logística | `admin@andina.example` | `Demo-Company-2026!` |
| Company Admin de Harbor Analytics | `admin@harbor.example` | `Demo-Company-2026!` |

- Se habilita con `DemoData__Enabled=true`, que ya fijan `compose.yaml` y el perfil de ejecución local.
- Fuera de `Development` la API exige `DemoData__PlatformAdminPassword` y `DemoData__CompanyPassword`, y no arranca si faltan o si son las contraseñas públicas.
- En la web, entre por https://localhost:7255/login con cualquiera de estas cuentas; la página `/account` muestra el correo, el rol y la empresa, y permite cerrar la sesión.
- Las pantallas de administración se recorren así: el Platform Admin entra a `/companies`, registra una empresa en `/companies/new` (queda con una contraseña inicial) y puede suspenderla o reactivarla; el Company Admin nuevo inicia sesión, cambia su contraseña y edita la empresa en `/company`. Al suspender la empresa, la sesión de su administrador termina y la web lo lleva al inicio de sesión.
- Desde la API: `POST /auth/login` con `{ "email": "...", "password": "..." }`; luego `GET /auth/me` con el token recibido.
- La recuperación de contraseña se recorre así: en `/login`, «¿Olvidaste tu contraseña?» lleva a `/forgot-password`; el correo llega a Mailpit (http://localhost:8025) con un enlace a `/reset-password` que sirve una sola vez durante 1 hora. Con la contraseña nueva se inicia sesión y la anterior deja de servir. Desde la API: `POST /auth/forgot-password` con `{ "email": "..." }` y `POST /auth/reset-password` con `{ "email": "...", "token": "...", "newPassword": "..." }`. En Compose, `Mail__*` y `Web__BaseUrl` ya están definidos; fuera de él la API no arranca sin `Mail:Host`, `Mail:From` y `Web:BaseUrl`.
- Las invitaciones se recorren así: el Company Admin abre `/users` (menú «Usuarios»), invita con un correo y un rol y la cuenta aparece como pendiente; el correo llega a Mailpit (http://localhost:8025) con un enlace a `/accept-invitation` que sirve una sola vez durante 7 días. Con la contraseña elegida la cuenta queda activa y ya inicia sesión; «Reenviar» manda un enlace nuevo y cualquiera de los dos gasta al otro. Desde la API: `POST /users/invitations`, `GET /users`, `POST /users/{id}/invitation` y `POST /auth/accept-invitation` con `{ "email": "...", "token": "...", "newPassword": "..." }`.
- La administración de usuarios se recorre así: en `/users` cada cuenta tiene un selector de rol con «Cambiar» y «Desactivar». Cambiar el rol termina las sesiones de esa cuenta, y el siguiente inicio de sesión ya trae el rol nuevo. «Desactivar» pide confirmación y es definitivo: la cuenta no vuelve a entrar y su correo queda ocupado, salvo que se anonimice a su empleado. La empresa siempre conserva al menos un Company Admin activo. Desde la API: `PUT /users/{id}/role` con `{ "role": "Manager" }` y `POST /users/{id}/deactivation`.
- Los departamentos se recorren así: HR inicia sesión (una cuenta HR se crea invitándola como Company Admin desde `/users` con el rol «Hr»), abre `/departments` (menú «Departamentos»), crea departamentos raíz y subdepartamentos, renombra o mueve cada uno con su formulario y elimina con una confirmación; no se puede mover un departamento bajo sí mismo ni bajo un descendiente, repetir un nombre entre hermanos ni eliminar uno con subdepartamentos. Desde la API: `POST|GET /departments` y `PUT|DELETE /departments/{id}`, solo con el rol HR.
- Los cargos se recorren así: HR abre `/positions` (menú «Cargos»), crea un cargo, lo renombra con el formulario de su fila y lo elimina con una confirmación; no se puede repetir un nombre dentro de la empresa. La carga de demostración ya trae departamentos y cargos para las dos empresas. Desde la API: `POST|GET /positions` y `PUT|DELETE /positions/{id}`, solo con el rol HR.
- Los tipos de documento se recorren así: el Company Admin abre `/company`, entra a los tipos de documento (`/company/document-types`) y los crea, renombra o elimina; no se puede eliminar uno en uso.
- Los empleados se recorren así: HR abre `/employees` (menú «Empleados»), busca por nombre (sin distinguir mayúsculas ni tildes), departamento o cargo, registra uno en `/employees/new` y edita otro desde su nombre en la lista. Ante un rechazo, como un documento o un correo laboral repetidos, la pantalla conserva lo escrito. Desde la API: `GET|POST /employees` y `GET|PUT /employees/{id}`, solo con el rol HR.
- Los jefes y el historial se recorren así: al registrar o editar un empleado, HR escribe el correo laboral de su jefe (vacío lo quita); no puede ser la misma persona ni alguien que le reporta. Al editar, la fecha de vigencia viene con la de hoy y se usa cuando cambia el cargo, el departamento o el jefe; no puede ser futura ni anterior al último cambio, salvo para quien todavía no ingresó, porque el cambio solo corrige cómo va a empezar. El historial aparece debajo del formulario. Si otra persona cambió el empleado mientras tanto, no se guarda nada y la pantalla ofrece abrir los datos actuales. Desde la API: la edición exige la `version` que entrega la consulta y admite `managerEmail` y `effectiveFrom`; el historial se lee con `GET /employees/{id}/history`.
- La importación se recorre así: HR abre `/employees/import` (menú «Importar empleados»), descarga la plantilla, la llena y la sube. El archivo es CSV en UTF-8 separado por comas, con hasta 1.000 empleados y 1 MB; las fechas se escriben como `AAAA-MM-DD`; el cargo, el departamento y el tipo de documento, por su nombre; y el jefe, por su correo laboral, aunque venga en otra fila del mismo archivo. Si alguna fila tiene un error no se importa nada y la pantalla lista cada error con su fila, columna y motivo. Desde la API: `GET /employees/import/template` y `POST /employees/import` con el CSV como cuerpo de la petición, solo con el rol HR.
- La privacidad se recorre así: en la ficha de un empleado, HR usa «Descargar datos personales» y obtiene un archivo JSON con sus datos personales, su historial, sus bajas, su foto y sus cuentas (los límites están en la sección 3.13 del diseño); quien tiene un empleado vinculado a su cuenta, sea cual sea su rol, descarga lo suyo con «Descargar mis datos» en el menú. En la ficha de quien se fue, «Anonimizar» pide confirmación y **no se puede deshacer**: quita nombre, documento, correos, teléfono, dirección y foto, desactiva sus cuentas y conserva el historial. Si la persona tiene una cuenta sin desactivar de HR o Company Admin (aunque la invitación siga pendiente), un Company Admin la desactiva o le cambia el rol antes. Desde la API: `GET /employees/{id}/data-export` (HR), `GET /me/data-export` y `POST /employees/{id}/anonymization` con `{ "version": 1 }` (HR).
- Las noticias se recorren así: toda cuenta de empresa abre `/news` (menú «Noticias») y lee cada noticia con su imagen; las direcciones `http://` y `https://` del texto son enlaces que abren en otra pestaña, y cualquier otra cosa (HTML, `javascript:`) se muestra como texto. El Company Admin además usa «Publicar noticia» (`/news/new`: título de hasta 120 caracteres, texto de hasta 5.000 e imagen opcional JPEG o PNG de hasta 1 MB), y en cada noticia «Editar» (con casilla para quitar la imagen) y «Eliminar», que pide confirmación y es definitivo. Si la API rechaza algo, la pantalla lo explica y conserva lo escrito; si solo falla la imagen, el texto queda guardado. Desde la API: `POST /news` con `{ "title": "...", "body": "..." }`, `PUT /news/{id}` con la `version` consultada, `PUT /news/{id}/image` con los bytes de la imagen y `GET /news?page=1`.
- Tras 5 intentos fallidos seguidos, la cuenta se bloquea 5 minutos. La web responde lo mismo si la cuenta no existe, la contraseña es incorrecta, la cuenta está bloqueada o la empresa está suspendida.
- La sesión dura lo que el token de la API (1 hora). El token queda dentro de la cookie cifrada de la web, que no es legible desde scripts. Las claves de cifrado (DataProtection) están en los volúmenes `api-keys` y `web-keys`, así que reiniciar los servicios no cierra las sesiones; `docker compose down -v` las borra.

### Sin contenedores

Necesita una base PostgreSQL propia, preparada así:

1. Ejecute `deploy/db/init-roles.sql` como superusuario y asigne contraseña a `corehr_migrator` y `corehr_app`.
2. Aplique las migraciones, con la cadena de conexión de `corehr_migrator` en `COREHR_MIGRATIONS_CONNECTION`:

   ```bash
   dotnet tool restore
   dotnet tool run dotnet-ef database update --project src/CoreHr.Infrastructure
   ```

3. Defina `ConnectionStrings__CoreHr` con la cadena de conexión de `corehr_app` e inicie cada aplicación en su propia terminal:

   ```bash
   dotnet dev-certs https --trust   # una sola vez por máquina
   dotnet run --project src/CoreHr.Api --launch-profile https
   dotnet run --project src/CoreHr.Web --launch-profile https
   ```

## Estructura

```text
src/
  CoreHr.Domain          Entidades y reglas de negocio
  CoreHr.Application     Casos de uso
  CoreHr.Infrastructure  Persistencia
  CoreHr.Api             API HTTP
  CoreHr.Contracts       Tipos compartidos entre la API y la web
  CoreHr.Web             Aplicación web con Blazor
tests/                   Pruebas de dominio, arquitectura, integración, web y extremo a extremo
deploy/                  Dockerfile, scripts de base de datos y de certificado
```

## Documentación

Las especificaciones usan OpenSpec (`npm install` y `npx openspec list`; requiere Node 22.20 o posterior).

- [Requerimientos](docs/requirements.md)
- [Diseño técnico](docs/design.md)
- [Especificaciones de lo construido](openspec/specs)
- [Cambios archivados](openspec/changes/archive)
- [Historial de la entrega 1](docs/history/entrega-1.md)
