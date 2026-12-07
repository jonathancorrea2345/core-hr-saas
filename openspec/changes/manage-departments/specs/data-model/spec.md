## MODIFIED Requirements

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
