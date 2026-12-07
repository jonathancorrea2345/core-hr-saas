# Spec Delta

## MODIFIED Requirements

### Requirement: Registro de cambios de empleados
Crear o editar un empleado SHALL registrar la cuenta, el momento, el empleado y cada campo cambiado. Para departamento, cargo, jefe y fecha de ingreso SHALL guardar los valores anterior y nuevo. Para nombre, apellido, documento, correos, teléfono y dirección MUST NOT guardar ningún valor.

#### Scenario: Cambio de teléfono
- **WHEN** HR cambia el teléfono de un empleado
- **THEN** queda un registro con el empleado y el campo, sin el teléfono anterior ni el nuevo

#### Scenario: Cambio de cargo
- **WHEN** HR cambia el cargo
- **THEN** queda un registro con el empleado y los cargos anterior y nuevo

#### Scenario: Cambio de jefe
- **WHEN** HR cambia el jefe
- **THEN** queda un registro con los identificadores del jefe anterior y del nuevo, sin sus correos ni nombres

#### Scenario: Sin cambios o rechazado
- **WHEN** se guarda sin cambios o la petición se rechaza
- **THEN** no se registra nada
