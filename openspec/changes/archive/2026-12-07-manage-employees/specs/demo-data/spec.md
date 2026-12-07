# Spec Delta

## ADDED Requirements

### Requirement: Empleados demo
Cuando la carga está habilitada, el sistema SHALL cargar entre 15 y 25 empleados ficticios en cada empresa ficticia, repartidos en sus departamentos y cargos. Solo SHALL cargarlos en una empresa sin empleados.

#### Scenario: Primer arranque
- **WHEN** la API arranca con la carga habilitada
- **THEN** cada empresa ficticia tiene sus empleados

#### Scenario: Segundo arranque
- **WHEN** HR ha editado un empleado demo y la API arranca otra vez
- **THEN** no se crea ni se modifica ningún empleado
