# Integración continua

## Purpose

Detecta de forma automática que un cambio rompe la compilación o las pruebas.

## Requirements

### Requirement: Compilación y pruebas automáticas
Un flujo de GitHub Actions SHALL restaurar, compilar y ejecutar `dotnet test` en Linux en cada push y pull request. MUST NOT desplegar.

#### Scenario: Push al repositorio
- **WHEN** se hace push o se abre un pull request
- **THEN** el flujo compila y ejecuta las pruebas
