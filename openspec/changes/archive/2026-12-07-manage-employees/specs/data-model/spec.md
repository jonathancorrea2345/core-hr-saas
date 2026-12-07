# Spec Delta

## ADDED Requirements

### Requirement: Tipos de documento y empleados por empresa
Las tablas `identity_document_types` y `employees` SHALL tener `tenant_id`, filtro de consulta de EF Core y política de Row-Level Security. Un empleado MUST NOT poder referenciar un departamento, cargo o tipo de otra empresa. La base MUST rechazar documentos y correos laborales repetidos en la empresa y el borrado de una referencia en uso. `corehr_app` MUST NOT poder borrar empleados.

#### Scenario: Referencia de otra empresa
- **WHEN** se inserta un empleado con un cargo de otra empresa
- **THEN** la base rechaza la inserción

#### Scenario: Borrar un empleado
- **WHEN** la aplicación intenta borrar un empleado
- **THEN** la base lo rechaza por falta de permiso

#### Scenario: Aislamiento
- **WHEN** una consulta se ejecuta con la empresa de un usuario, aun con SQL directo
- **THEN** solo ve los registros de esa empresa
