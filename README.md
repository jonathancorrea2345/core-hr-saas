# Core HR SaaS

Sistema de recursos humanos multiempresa (multi-tenant): cada empresa administra sus empleados, su estructura organizacional y su organigrama. Disponible en español e inglés.

> **Estado: en desarrollo.** Ya se puede iniciar sesión y administrar empresas por la API; todavía no hay pantallas para ello ni otras funcionalidades. No almacene datos reales.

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

Entrega 2A, inicio de sesión (completada): aislamiento de `companies`, cuentas con ASP.NET Core Identity, inicio de sesión con bloqueo temporal, datos de demostración y páginas de inicio y cierre de sesión en la web.

Entrega 2B-1, administración de empresas (API y pantallas, completada): el Platform Admin registra, lista, suspende y reactiva empresas (`POST|GET /companies`, `POST /companies/{id}/suspend|reactivate`); el Company Admin lee y edita la configuración de la suya (`GET|PUT /company`) y cada cambio queda en un registro de auditoría inalterable. La API revalida la cuenta y su empresa en cada petición, exige cambiar la contraseña inicial (`POST /auth/change-password`) y cuenta las contraseñas actuales incorrectas para el bloqueo temporal. La web ofrece las pantallas de estas funciones: `/companies` y `/companies/new` para el Platform Admin, `/company` para el Company Admin y `/change-password` para cualquier cuenta; una cuenta con contraseña inicial es llevada a cambiarla antes de usar otra página.

Entrega 2B-2, usuarios (API y pantallas, completada): el Company Admin invita cuentas con un correo y un rol (`POST /users/invitations`) y la persona define su contraseña con un enlace de un solo uso que vence a los 7 días; cualquiera recupera su contraseña desde «¿Olvidaste tu contraseña?» (`/forgot-password`). El Company Admin lista las cuentas de su empresa (`GET /users`), reenvía invitaciones, cambia el rol de una cuenta (`PUT /users/{id}/role`) y la desactiva para siempre (`POST /users/{id}/deactivation`); ambos cambios terminan las sesiones de la cuenta y la empresa conserva siempre al menos un Company Admin activo. La web ofrece `/users`, `/accept-invitation`, `/forgot-password`, `/reset-password` y la confirmación `/users/{id}/deactivate`.

Entregas posteriores: departamentos y cargos, empleados, organigrama e importación desde CSV.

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

Al iniciar, la API carga dos empresas ficticias y sus cuentas, sin duplicar nada si se repite. Las contraseñas son públicas y están en `src/CoreHr.Api/appsettings.Development.json`: solo sirven con datos ficticios.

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
- La administración de usuarios se recorre así: en `/users` cada cuenta tiene un selector de rol con «Cambiar» y «Desactivar». Cambiar el rol termina las sesiones de esa cuenta, y el siguiente inicio de sesión ya trae el rol nuevo. «Desactivar» pide confirmación y es definitivo: la cuenta no vuelve a entrar y su correo queda ocupado. La empresa siempre conserva al menos un Company Admin activo. Desde la API: `PUT /users/{id}/role` con `{ "role": "Manager" }` y `POST /users/{id}/deactivation`.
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
tests/                   Pruebas de dominio, arquitectura e integración
deploy/                  Dockerfile, scripts de base de datos y de certificado
```

## Documentación

Las especificaciones usan OpenSpec (`npm install` y `npx openspec list`; requiere Node 22.20 o posterior).

- [Requerimientos](docs/requirements.md)
- [Diseño técnico](docs/design.md)
- [Especificaciones de lo construido](openspec/specs)
- [Cambios archivados](openspec/changes/archive)
- [Historial de la entrega 1](docs/history/entrega-1.md)
