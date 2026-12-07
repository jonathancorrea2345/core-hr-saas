# Spec Delta

## ADDED Requirements

### Requirement: Recorrido de jefes e historial
La suite SHALL verificar que HR asigna un jefe, cambia un cargo y ve el historial, e incluir esas pantallas en la comprobación de 390 píxeles.

#### Scenario: Jefe y ascenso
- **WHEN** HR asigna un jefe a un empleado que creó y luego cambia su cargo
- **THEN** la ficha muestra el jefe y las entradas del historial
