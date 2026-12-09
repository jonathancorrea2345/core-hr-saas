# Spec Delta

## ADDED Requirements

### Requirement: Registro de las ediciones de contacto del propio empleado
Cada edición de teléfono, correo personal o dirección hecha por el Employee sobre su propio perfil SHALL registrarse como la de HR: la cuenta que la hizo, el momento en UTC y cada campo cambiado con su valor anterior y nuevo. Una edición rechazada MUST NOT registrar nada.

#### Scenario: Edición correcta
- **WHEN** un Employee cambia su teléfono
- **THEN** queda un registro con su cuenta, el momento, el campo y los valores anterior y nuevo

#### Scenario: Edición rechazada
- **WHEN** la edición responde 409 o 400
- **THEN** no queda ningún registro
