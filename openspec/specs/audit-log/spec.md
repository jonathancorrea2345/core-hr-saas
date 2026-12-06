# audit-log Specification

## Purpose

Deja constancia de quién cambió qué y cuándo en cada empresa, sin que nadie pueda alterar ese registro.

## Requirements

### Requirement: Registro de cambios de configuración
Cada cambio de la configuración de una empresa SHALL registrar la cuenta que lo hizo, el momento en UTC, el campo y su valor anterior y nuevo. Suspender o reactivar una empresa MUST registrarse del mismo modo.

#### Scenario: Edición de la configuración
- **WHEN** el Company Admin cambia el nombre de su empresa
- **THEN** queda un registro con su cuenta, el momento, el campo `name` y los valores anterior y nuevo

#### Scenario: Suspensión
- **WHEN** el Platform Admin suspende una empresa
- **THEN** queda un registro con su cuenta, el momento y el cambio de estado

#### Scenario: Sin cambios
- **WHEN** se guarda una edición con los mismos valores que ya tenía la empresa
- **THEN** no se registra nada

#### Scenario: Cambio rechazado
- **WHEN** un cambio se rechaza por datos inválidos
- **THEN** no se registra nada

### Requirement: Registro inalterable y aislado
Los registros MUST NOT poder modificarse ni borrarse, y una empresa MUST NOT poder leer los de otra.

#### Scenario: Modificar o borrar
- **WHEN** la aplicación intenta modificar o borrar un registro
- **THEN** la base de datos lo rechaza

#### Scenario: Registros de otra empresa
- **WHEN** la empresa A consulta los registros, aun con SQL directo
- **THEN** solo obtiene los suyos
