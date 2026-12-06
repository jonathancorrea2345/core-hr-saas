# Spec Delta

## MODIFIED Requirements

### Requirement: Origen de la empresa
La empresa SHALL provenir del usuario autenticado. Ningún endpoint MUST aceptarla como parámetro de la petición.

#### Scenario: Petición autenticada
- **WHEN** una cuenta de empresa hace una petición
- **THEN** la operación actúa para la empresa de la cuenta

#### Scenario: Antes de la autenticación
- **WHEN** una petición todavía no está autenticada
- **THEN** no actúa para ninguna empresa

## ADDED Requirements

### Requirement: Empresas aisladas
Una empresa MUST NOT leer ni modificar los datos de otra empresa, tampoco con SQL directo.

#### Scenario: Consulta de empresas
- **WHEN** la empresa A consulta o modifica empresas
- **THEN** solo alcanza su propia empresa

### Requirement: Cuentas aisladas
Una empresa MUST NOT leer ni modificar cuentas de otra ni del Platform Admin. Antes de autenticar, la única consulta entre empresas SHALL devolver solo la empresa de un correo.

#### Scenario: Consulta de cuentas
- **WHEN** la empresa A consulta cuentas, aun con SQL directo
- **THEN** solo obtiene las suyas
