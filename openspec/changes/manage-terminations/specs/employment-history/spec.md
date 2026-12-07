# Spec Delta

## ADDED Requirements

### Requirement: Bajas y reingresos en el historial
El historial SHALL mostrar cada baja con su fecha y motivo, y cada reingreso con su fecha y la situación con la que volvió. Las correcciones del mismo día MUST NOT cruzar una baja: un reingreso con la misma situación de antes se conserva.

#### Scenario: Se fue y volvió
- **WHEN** HR consulta a quien fue dado de baja y reingresó
- **THEN** ve, del más reciente al más antiguo, el reingreso, la baja y lo anterior

#### Scenario: Corregir el reingreso
- **WHEN** HR cambia el cargo con la fecha del reingreso y deja el que tenía antes de la baja
- **THEN** la entrada del reingreso se conserva con ese cargo

#### Scenario: Fecha de ingreso después de una baja
- **WHEN** HR mueve la fecha de ingreso más allá de la primera baja
- **THEN** la API responde 400 indicando el campo y no cambia nada
