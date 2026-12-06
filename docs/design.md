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
- Pendiente para la entrega 2B: revalidar la empresa y la cuenta en cada petición, porque hoy un cambio solo se nota cuando vence el token.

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
- Pruebas: xUnit, con Testcontainers para PostgreSQL.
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
2. Empresas, usuarios y autenticación, con datos iniciales del Platform Admin y dos empresas demo con sus Company Admins. Las empresas demo se pueden cargar en cualquier entorno, incluido producción, cuando la configuración lo habilita; la carga se puede repetir sin duplicar datos, usa solo datos ficticios y en desarrollo usa las contraseñas ficticias de `appsettings.Development.json`; en cualquier otro entorno las toma de variables de entorno y rechaza las públicas. Las migraciones no cargan datos.
3. Departamentos y cargos
4. Empleados, jefes e historial
5. Organigrama
6. Importación desde CSV

Los datos demo crecen con las entregas: empresas y Company Admins (2), departamentos y cargos (3), empleados con sus jefes e historial (4); el organigrama (5) usa esos datos. Cada empresa demo tiene entre 15 y 25 empleados en tres niveles jerárquicos, y las dos son distintas para que se note el aislamiento. Todos los datos demo son ficticios.

Los requerimientos de auditoría, localización y privacidad se aplican desde la primera parte que los toque.
