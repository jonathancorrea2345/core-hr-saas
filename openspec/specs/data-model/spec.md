# Modelo de datos base

## Purpose

Define las tablas mínimas necesarias para probar el aislamiento entre empresas. El comportamiento de departamentos (FR-11) corresponde a la entrega 3.

## Requirements

### Requirement: Empresas
La tabla `companies` SHALL tener `id`, `identifier`, `name`, `time_zone`, `default_language`, `status` y `created_at`, con `identifier` único.

#### Scenario: Identificador duplicado
- **WHEN** se guardan dos empresas con el mismo identificador
- **THEN** la base de datos rechaza la operación

### Requirement: Departamentos
La tabla `departments` SHALL tener `id`, `tenant_id`, `name`, `parent_id` y `created_at`. `tenant_id` SHALL referenciar a `companies` y el departamento padre MUST pertenecer a la misma empresa.

#### Scenario: Padre de otra empresa
- **WHEN** se asigna como padre un departamento de otra empresa
- **THEN** la base de datos rechaza la operación

### Requirement: Fechas en UTC
Las marcas de tiempo SHALL almacenarse en UTC.

#### Scenario: Lectura de una fecha guardada
- **WHEN** se guarda y se vuelve a leer una empresa
- **THEN** la fecha de creación conserva el mismo instante en UTC
