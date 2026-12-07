# Spec Delta

## ADDED Requirements

### Requirement: Recorrido de empleados
La suite SHALL verificar que HR crea un empleado, lo encuentra con los filtros y lo edita, e incluir sus pantallas en la comprobación de 390 píxeles.

#### Scenario: Alta, búsqueda y edición
- **WHEN** HR crea un empleado, lo busca por su apellido y cambia su teléfono
- **THEN** la lista lo muestra y la ficha conserva el teléfono nuevo
