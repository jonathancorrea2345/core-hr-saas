# Spec Delta

## ADDED Requirements

### Requirement: Auditoría de activos
Crear, editar y retirar un activo, asignarlo a un empleado y registrar su devolución SHALL dejar un registro con la cuenta que lo hizo, el momento en UTC y el activo afectado (y el empleado, si es una asignación o devolución). El registro MUST NOT guardar el nombre, el código ni ningún otro contenido del activo, y una operación rechazada o que no cambia nada MUST NOT registrarse.

#### Scenario: Asignar
- **WHEN** HR asigna un activo a un empleado
- **THEN** queda un registro `asset.assigned` con su cuenta, el momento, el activo y el empleado, y sin nombre ni código

#### Scenario: Operación rechazada
- **WHEN** HR intenta asignar un activo ya asignado
- **THEN** no se registra nada
