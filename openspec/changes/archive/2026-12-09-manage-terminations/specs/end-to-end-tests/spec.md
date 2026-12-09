# Spec Delta

## ADDED Requirements

### Requirement: Recorrido de baja y reingreso
La suite SHALL verificar que HR da de baja a un jefe reasignando sus reportes y lo reingresa, e incluir esas pantallas en la comprobación de 390 píxeles.

#### Scenario: Baja y regreso
- **WHEN** HR da de baja a un empleado que creó y luego lo reingresa
- **THEN** desaparece de la lista de activos, vuelve a aparecer y su historial muestra ambos hechos
