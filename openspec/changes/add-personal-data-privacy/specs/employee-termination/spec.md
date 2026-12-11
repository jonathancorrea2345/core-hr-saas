# Spec Delta

## MODIFIED Requirements

### Requirement: Reingresar
La API SHALL permitir a HR reingresar a un empleado de baja que no fue anonimizado, indicando la fecha, el cargo, el departamento, el jefe opcional y la versión consultada. La fecha MUST ser posterior o igual a la de la baja y no futura. El empleado vuelve a estar activo y conserva su fecha de ingreso original.

#### Scenario: Reingreso
- **WHEN** HR reingresa con una fecha posterior a la baja
- **THEN** el empleado queda activo y el historial conserva la baja y agrega el reingreso

#### Scenario: Fecha no admitida
- **WHEN** la fecha es anterior a la baja o futura
- **THEN** la API responde 400 indicando el campo y no cambia nada

#### Scenario: Empleado anonimizado
- **WHEN** HR reingresa a un empleado anonimizado, con cualquier fecha
- **THEN** la API responde 409 y no cambia nada
