# Spec Delta

## MODIFIED Requirements

### Requirement: Registro de las ediciones de contacto del propio empleado
Cada edición de teléfono, correo personal o dirección hecha por el Employee sobre su propio perfil SHALL registrarse como la de HR: la cuenta que la hizo, el momento en UTC y cada campo cambiado, sin ningún valor. Una edición rechazada MUST NOT registrar nada.

#### Scenario: Edición correcta
- **WHEN** un Employee cambia su teléfono
- **THEN** queda un registro con su cuenta, el momento y el campo, sin el teléfono anterior ni el nuevo

#### Scenario: Edición rechazada
- **WHEN** la edición responde 409 o 400
- **THEN** no queda ningún registro
