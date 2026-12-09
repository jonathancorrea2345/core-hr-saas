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
La tabla `departments` SHALL tener `id`, `tenant_id`, `name`, `parent_id` y `created_at`. `tenant_id` SHALL referenciar a `companies` y el departamento padre MUST pertenecer a la misma empresa. Dentro de una empresa, dos departamentos con el mismo padre, o ambos sin padre, MUST NOT tener el mismo nombre, sin distinguir mayúsculas de minúsculas.

#### Scenario: Padre de otra empresa
- **WHEN** se asigna como padre un departamento de otra empresa
- **THEN** la base de datos rechaza la operación

#### Scenario: Nombre repetido entre hermanos
- **WHEN** se inserta un departamento con el mismo nombre que un hermano, aunque cambien las mayúsculas
- **THEN** la base de datos rechaza la operación

#### Scenario: Nombre repetido entre raíces
- **WHEN** se inserta un departamento sin padre con el nombre de otro departamento raíz de la misma empresa
- **THEN** la base de datos rechaza la operación

#### Scenario: Mismo nombre bajo otro padre
- **WHEN** se inserta un departamento con un nombre que ya existe bajo un padre distinto
- **THEN** la base de datos lo acepta

### Requirement: Fechas en UTC
Las marcas de tiempo SHALL almacenarse en UTC.

#### Scenario: Lectura de una fecha guardada
- **WHEN** se guarda y se vuelve a leer una empresa
- **THEN** la fecha de creación conserva el mismo instante en UTC

### Requirement: Cargos por empresa
La tabla `positions` SHALL guardar los cargos de una empresa con `id`, `tenant_id`, `name` y `created_at`, con filtro de consulta de EF Core y política de Row-Level Security por `tenant_id`. La base de datos MUST rechazar dos cargos de la misma empresa con el mismo nombre, sin distinguir mayúsculas, con un índice único sobre `(tenant_id, lower(name))`. `corehr_app` SHALL tener solo `SELECT`, `INSERT`, `UPDATE` y `DELETE` sobre la tabla.

#### Scenario: Nombre repetido con otras mayúsculas
- **WHEN** se inserta un cargo cuyo nombre solo difiere en mayúsculas de otro de la misma empresa
- **THEN** la base rechaza la inserción

#### Scenario: Mismo nombre en otra empresa
- **WHEN** se inserta un cargo con el nombre de un cargo de otra empresa
- **THEN** la base lo acepta

#### Scenario: Aislamiento
- **WHEN** una consulta se ejecuta con la empresa de un usuario
- **THEN** solo ve los cargos de esa empresa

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

### Requirement: Jefes e historial por empresa
El historial SHALL tener `tenant_id`, filtro de consulta de EF Core y política de Row-Level Security. La base MUST rechazar un jefe de otra empresa, un empleado como su propio jefe y dos entradas de un empleado con la misma fecha.

#### Scenario: Jefe de otra empresa
- **WHEN** se guarda como jefe un empleado de otra empresa
- **THEN** la base lo rechaza

#### Scenario: Aislamiento del historial
- **WHEN** una consulta se ejecuta con la empresa de un usuario, aun con SQL directo
- **THEN** solo ve el historial de esa empresa

### Requirement: Bajas por empresa
Las bajas SHALL tener `tenant_id`, filtro de consulta de EF Core y política de Row-Level Security. La base MUST rechazar un empleado activo sin cargo o sin departamento, y dos bajas sin reingreso del mismo empleado.

#### Scenario: Activo sin departamento
- **WHEN** se guarda un empleado activo sin departamento
- **THEN** la base lo rechaza

#### Scenario: Aislamiento de las bajas
- **WHEN** una consulta se ejecuta con la empresa de un usuario, aun con SQL directo
- **THEN** solo ve las bajas de esa empresa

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
