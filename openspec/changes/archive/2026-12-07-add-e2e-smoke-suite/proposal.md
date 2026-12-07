# Proposal

## Why

Ninguna prueba recorre la aplicación completa: las de la web usan una API simulada y las de la API no usan navegador. La revisión en navegador es manual y no deja una prueba de regresión.

## What Changes

- Una suite pequeña de pruebas de extremo a extremo que usa un navegador real contra la aplicación levantada con Compose.
- Cuatro recorridos: iniciar y cerrar sesión; invitar y aceptar; departamentos y cargos; pantalla estrecha sin desborde.
- Un job de CI aparte que levanta la aplicación y ejecuta la suite.

Quedan fuera la recuperación de contraseña, la administración de empresas y la desactivación de usuarios. El aspecto visual se sigue revisando a mano.

## Capabilities

### New Capabilities
- `end-to-end-tests`: recorridos que verifican la aplicación completa desde el navegador.

### Modified Capabilities

## Impact

- Proyecto nuevo `tests/CoreHr.E2E.Tests` con la dependencia `Microsoft.Playwright`.
- `.github/workflows/ci.yml`, `CoreHr.slnx`, `README.md` y `docs/design.md`.
- No cambia el comportamiento de la aplicación.
