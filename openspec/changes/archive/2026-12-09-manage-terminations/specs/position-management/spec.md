# Spec Delta

## MODIFIED Requirements

### Requirement: Renombrar y eliminar cargos
La API SHALL permitir a HR renombrar y eliminar un cargo de su empresa. Un cargo en uso MUST NOT poder eliminarse. Un cargo de otra empresa y uno que no existe MUST dar el mismo 404.

#### Scenario: Renombrar
- **WHEN** HR renombra un cargo con un nombre válido y libre
- **THEN** la API responde 204 y la lista muestra el nombre nuevo

#### Scenario: Eliminar
- **WHEN** HR elimina un cargo de su empresa
- **THEN** la API responde 204 y el cargo deja de aparecer

#### Scenario: Cargo en uso
- **WHEN** HR elimina un cargo que tiene algún empleado activo
- **THEN** la API responde 409, la pantalla explica el motivo y el cargo se conserva

#### Scenario: Cargo de quienes están de baja
- **WHEN** HR elimina un cargo que solo tuvieron personas hoy de baja
- **THEN** la API responde 204 y sus historiales siguen mostrando el nombre

#### Scenario: Cargo ajeno o inexistente
- **WHEN** HR renombra o elimina un cargo de otra empresa o uno que no existe
- **THEN** la API responde 404 en ambos casos y no cambia nada
