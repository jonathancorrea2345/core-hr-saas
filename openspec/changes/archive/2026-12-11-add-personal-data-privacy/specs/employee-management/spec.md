# Spec Delta

## MODIFIED Requirements

### Requirement: Estado del empleado
Cada empleado SHALL estar activo o de baja. Quien está de baja MUST NOT poder editarse hasta reingresar, y su documento y su correo laboral SHALL seguir ocupados mientras no se anonimice.

#### Scenario: Editar a quien está de baja
- **WHEN** HR edita un empleado de baja
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Documento de quien está de baja
- **WHEN** HR crea un empleado con el documento o el correo laboral de alguien de baja que no fue anonimizado
- **THEN** la API responde 409
