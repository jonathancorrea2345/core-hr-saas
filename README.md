# Core HR SaaS

Sistema de recursos humanos multiempresa (multi-tenant): cada empresa administra sus empleados, su estructura organizacional y su organigrama. Disponible en español e inglés.

> **Estado: en desarrollo.** Todavía no hay funcionalidades utilizables ni autenticación. No almacene datos reales.

## Avance

Entrega 1, base del proyecto:

| Tarea | Estado |
|---|---|
| Estructura de la solución y pruebas de dependencias entre capas | Completada |
| Esquema de base de datos, migración y roles | Completada |
| Aislamiento entre empresas (filtros de consulta y Row-Level Security) | Completada |
| Estado de la API y página web de estado | Completada |
| Entorno con Docker Compose | Completada |
| Integración continua | Pendiente |

Entregas posteriores: empresas y autenticación, departamentos y cargos, empleados, organigrama e importación desde CSV.

## Tecnología

- .NET 10: API con ASP.NET Core y aplicación web con Blazor
- PostgreSQL con Entity Framework Core
- Clean Architecture y TDD con xUnit y Testcontainers

Entorno local con Docker Compose y Mailpit. Previsto: ASP.NET Core Identity.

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

Para ejecutar la API y la web sin contenedores, necesita una base propia, la variable `ConnectionStrings__CoreHr` y confiar en el certificado de .NET con `dotnet dev-certs https --trust`.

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
- [Cambio en curso: completar la base](openspec/changes/complete-foundation)
- [Historial de la entrega 1](docs/history/entrega-1.md)
