# Spec Delta

## MODIFIED Requirements

### Requirement: Eliminar un departamento
La API SHALL permitir a HR eliminar un departamento de su empresa que no tenga subdepartamentos ni empleados activos.

#### Scenario: Sin subdepartamentos
- **WHEN** HR elimina un departamento sin subdepartamentos
- **THEN** la API responde 204 y el departamento ya no aparece en la lista

#### Scenario: Con subdepartamentos
- **WHEN** HR elimina un departamento que tiene subdepartamentos
- **THEN** la API responde 409 y no se elimina nada

#### Scenario: Con empleados
- **WHEN** HR elimina un departamento que tiene empleados activos
- **THEN** la API responde 409, la pantalla explica el motivo y no se elimina nada

#### Scenario: Solo quienes están de baja
- **WHEN** HR elimina un departamento donde solo trabajaron personas hoy de baja
- **THEN** la API responde 204 y sus historiales siguen mostrando el nombre
