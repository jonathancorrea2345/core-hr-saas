# Spec Delta

## ADDED Requirements

### Requirement: Solo los activos pueden ser jefes
La API MUST rechazar como jefe a quien está de baja, con la misma respuesta que un correo desconocido.

#### Scenario: Jefe de baja
- **WHEN** HR indica como jefe el correo de alguien de baja
- **THEN** la API responde 400 indicando el campo y no cambia nada
