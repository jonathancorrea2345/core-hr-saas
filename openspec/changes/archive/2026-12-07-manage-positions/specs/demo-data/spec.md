# demo-data Specification

## ADDED Requirements

### Requirement: Departamentos y cargos demo
Cuando la carga está habilitada, el sistema SHALL cargar para cada empresa ficticia una pequeña jerarquía de departamentos y un conjunto de cargos con nombres ficticios. Repetir la carga MUST NOT duplicarlos.

#### Scenario: Habilitada
- **WHEN** la API arranca con la carga habilitada
- **THEN** cada empresa ficticia tiene sus departamentos y sus cargos

#### Scenario: Segundo arranque
- **WHEN** la API arranca otra vez con la carga habilitada
- **THEN** no se duplican departamentos ni cargos
