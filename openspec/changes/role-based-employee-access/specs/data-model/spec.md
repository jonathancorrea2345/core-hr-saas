# Spec Delta

## ADDED Requirements

### Requirement: Cuentas vinculadas a empleados por empresa
La cuenta MAY guardar el empleado al que está vinculada, y la base de datos MUST rechazar un vínculo con un empleado de otra empresa o con uno que ya tiene otra cuenta. La migración concede a `corehr_app` solo el acceso que necesita y deja intactas las cuentas existentes, sin vínculo.

#### Scenario: Empleado de otra empresa
- **WHEN** se intenta vincular una cuenta con un empleado de otra empresa
- **THEN** la base de datos rechaza la operación

#### Scenario: Empleado con otra cuenta
- **WHEN** se intenta vincular una segunda cuenta al mismo empleado
- **THEN** la base de datos rechaza la operación

#### Scenario: Cuentas existentes
- **WHEN** se aplica la migración
- **THEN** las cuentas existentes siguen iguales y sin vínculo
