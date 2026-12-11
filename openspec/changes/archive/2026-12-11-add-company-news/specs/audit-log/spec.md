# Spec Delta

## ADDED Requirements

### Requirement: Registro de las noticias
Crear, editar y eliminar una noticia SHALL registrarse con la cuenta que lo hizo, el momento en UTC, la acción y la noticia afectada. El registro MUST NOT guardar el título, el texto ni la imagen, y una acción rechazada MUST NOT registrar nada.

#### Scenario: Crear, editar y eliminar
- **WHEN** el Company Admin crea, edita y elimina una noticia
- **THEN** quedan tres registros con su cuenta, el momento y la noticia, sin su contenido

#### Scenario: Acción rechazada
- **WHEN** la edición responde 409 o 400, o la eliminación responde 404
- **THEN** no se registra nada
