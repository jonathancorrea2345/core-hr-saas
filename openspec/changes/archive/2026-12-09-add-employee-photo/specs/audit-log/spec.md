# Spec Delta

## ADDED Requirements

### Requirement: Registro de los cambios de foto
El sistema SHALL registrar en la auditoría cuando un empleado pone, cambia (`employee.photo_changed`) o quita (`employee.photo_removed`) su foto, con la cuenta, el empleado y el momento. La entrada MUST NOT incluir el contenido de la imagen, su nombre de archivo ni su tamaño más allá de lo necesario para el registro.

#### Scenario: Cambio de foto
- **WHEN** un Employee sube una foto
- **THEN** la auditoría guarda `employee.photo_changed` con su cuenta y su empleado, y sin el contenido

#### Scenario: Foto quitada
- **WHEN** un Employee quita su foto
- **THEN** la auditoría guarda `employee.photo_removed` con su cuenta y su empleado
