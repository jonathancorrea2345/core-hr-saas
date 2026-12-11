# Spec Delta

## ADDED Requirements

### Requirement: Baja con activos sin devolver
Dar de baja a un empleado SHALL permitirse aunque tenga activos asignados sin devolver. Esos activos MUST seguir asignados a la persona, la ficha de quien dejó la empresa MUST mostrarlos, y HR MUST poder registrar su devolución después.

#### Scenario: Baja con activos
- **WHEN** HR da de baja a un empleado que tiene una laptop asignada
- **THEN** la baja se registra, la ficha sigue mostrando la laptop como sin devolver y HR puede registrar su devolución

#### Scenario: Sin activos
- **WHEN** HR da de baja a un empleado sin activos asignados
- **THEN** la baja se registra como siempre
