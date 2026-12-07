# Spec Delta

## ADDED Requirements

### Requirement: Jerarquía demo
Al cargar los empleados demo de una empresa, el sistema SHALL organizarlos en tres niveles jerárquicos, con su entrada inicial de historial.

#### Scenario: Primer arranque
- **WHEN** la API carga los empleados de una empresa ficticia sin empleados
- **THEN** hay una persona sin jefe, otras que le reportan y un tercer nivel que reporta a estas
