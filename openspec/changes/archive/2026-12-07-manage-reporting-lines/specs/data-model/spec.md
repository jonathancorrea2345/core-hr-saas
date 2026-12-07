# Spec Delta

## ADDED Requirements

### Requirement: Jefes e historial por empresa
El historial SHALL tener `tenant_id`, filtro de consulta de EF Core y política de Row-Level Security. La base MUST rechazar un jefe de otra empresa, un empleado como su propio jefe y dos entradas de un empleado con la misma fecha.

#### Scenario: Jefe de otra empresa
- **WHEN** se guarda como jefe un empleado de otra empresa
- **THEN** la base lo rechaza

#### Scenario: Aislamiento del historial
- **WHEN** una consulta se ejecuta con la empresa de un usuario, aun con SQL directo
- **THEN** solo ve el historial de esa empresa
