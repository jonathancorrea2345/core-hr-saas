# Spec Delta

## ADDED Requirements

### Requirement: Ediciones sobre datos desactualizados
Consultar un empleado SHALL entregar su versión, y editarlo MUST exigirla. Si el empleado cambió desde esa versión, la API SHALL rechazar la edición sin modificar nada.

#### Scenario: Otra persona guardó antes
- **WHEN** dos personas consultan un empleado, una guarda y después guarda la otra
- **THEN** la segunda recibe 409 y se conservan los cambios de la primera

#### Scenario: Cambia el correo del jefe
- **WHEN** cambia el correo laboral de un jefe mientras alguien edita a una persona que le reporta
- **THEN** esa edición recibe 409 y el jefe no cambia, aunque el correo anterior ya sea de otra persona

#### Scenario: Sin versión
- **WHEN** se edita sin indicar la versión
- **THEN** la API responde 400 y no cambia nada

#### Scenario: En la pantalla
- **WHEN** HR guarda un formulario desactualizado
- **THEN** ve el aviso, conserva lo escrito y puede volver a abrir el empleado para ver los datos actuales
