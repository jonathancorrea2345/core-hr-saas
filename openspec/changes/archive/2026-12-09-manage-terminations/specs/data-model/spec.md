# Spec Delta

## ADDED Requirements

### Requirement: Bajas por empresa
Las bajas SHALL tener `tenant_id`, filtro de consulta de EF Core y política de Row-Level Security. La base MUST rechazar un empleado activo sin cargo o sin departamento, y dos bajas sin reingreso del mismo empleado.

#### Scenario: Activo sin departamento
- **WHEN** se guarda un empleado activo sin departamento
- **THEN** la base lo rechaza

#### Scenario: Aislamiento de las bajas
- **WHEN** una consulta se ejecuta con la empresa de un usuario, aun con SQL directo
- **THEN** solo ve las bajas de esa empresa
