# Propuesta

## Why

La entrega 1 ya tiene la solución, el modelo de datos y el aislamiento entre empresas. Falta que el sistema se pueda levantar y verificar en local, y que las pruebas corran en cada cambio.

## What Changes

- T4: la API expone su estado y OpenAPI; la web muestra ese estado en español o inglés con MudBlazor.
- T5: todo el sistema se levanta con Docker Compose.
- T6: integración continua en GitHub Actions, sin despliegue.

## Capabilities

### New Capabilities
- `api-health`: estado de la API y su página en la web.
- `containers`: entorno local con Docker Compose.
- `continuous-integration`: compilación y pruebas automáticas.

### Modified Capabilities

Ninguna.

## Impact

`CoreHr.Api`, `CoreHr.Web`, `CoreHr.Contracts`, archivos de Docker, `.github/workflows` y `README.md`.

Fuera de alcance: despliegue continuo, autenticación, endpoints de empresas y departamentos, auditoría y producción.
