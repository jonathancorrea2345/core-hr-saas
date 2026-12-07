# Spec Delta

## ADDED Requirements

### Requirement: Registro de cambios de empleados
Crear o editar un empleado SHALL registrar la cuenta, el momento, el empleado y cada campo cambiado. Para departamento, cargo y fecha de ingreso SHALL guardar los valores anterior y nuevo. Para nombre, apellido, documento, correos, teléfono y dirección MUST NOT guardar ningún valor.

#### Scenario: Cambio de teléfono
- **WHEN** HR cambia el teléfono de un empleado
- **THEN** queda un registro con el empleado y el campo, sin el teléfono anterior ni el nuevo

#### Scenario: Cambio de cargo
- **WHEN** HR cambia el cargo
- **THEN** queda un registro con el empleado y los cargos anterior y nuevo

#### Scenario: Sin cambios o rechazado
- **WHEN** se guarda sin cambios o la petición se rechaza
- **THEN** no se registra nada

### Requirement: Registro de cambios de tipos de documento
Crear, renombrar o eliminar un tipo de documento SHALL registrar la cuenta, el momento y el cambio.

#### Scenario: Renombrar un tipo
- **WHEN** el Company Admin renombra un tipo
- **THEN** queda un registro con los nombres anterior y nuevo
