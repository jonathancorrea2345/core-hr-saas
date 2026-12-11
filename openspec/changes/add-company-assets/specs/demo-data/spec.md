# Spec Delta

## ADDED Requirements

### Requirement: Activos demo
Cuando la carga está habilitada, el sistema SHALL cargar entre 8 y 12 activos ficticios en cada empresa ficticia, al menos la mitad asignados a empleados demo, al menos uno disponible y al menos uno con una asignación ya devuelta. Solo SHALL cargarlos en una empresa sin activos, y MUST NOT crear un activo que otra carga ya creó.

#### Scenario: Primer arranque
- **WHEN** la API arranca con la carga habilitada
- **THEN** cada empresa ficticia tiene sus activos, con asignados, un disponible y uno con asignación devuelta

#### Scenario: Segundo arranque
- **WHEN** HR ha editado, asignado, devuelto o retirado un activo demo y la API arranca otra vez
- **THEN** no se crea ni se modifica ningún activo ni asignación
