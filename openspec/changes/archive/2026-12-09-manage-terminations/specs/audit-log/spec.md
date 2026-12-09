# Spec Delta

## ADDED Requirements

### Requirement: Registro de bajas y reingresos
Dar de baja, reingresar y anular una baja SHALL registrar la cuenta, el momento, el empleado, la acción y la fecha. MUST NOT guardar el motivo, porque el registro no se puede modificar y es un dato personal. Cada reporte reasignado SHALL registrarse como un cambio de jefe.

#### Scenario: Baja con reportes
- **WHEN** HR da de baja a un empleado con dos reportes
- **THEN** quedan el registro de la baja, sin el motivo, y un cambio de jefe por cada reporte

#### Scenario: Rechazada
- **WHEN** la baja o el reingreso se rechazan
- **THEN** no se registra nada
