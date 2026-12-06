# Spec Delta

## ADDED Requirements

### Requirement: Cuenta con invitación pendiente
Una cuenta que todavía no tiene contraseña porque su invitación no se aceptó MUST NOT poder iniciar sesión, y el inicio de sesión MUST responder lo mismo que para cualquier credencial no válida.

#### Scenario: Inicio de sesión de una cuenta pendiente
- **WHEN** alguien intenta iniciar sesión con el correo de una cuenta pendiente y cualquier contraseña
- **THEN** la API lo rechaza con la misma respuesta que para credenciales no válidas, sin revelar que la cuenta existe ni que está pendiente
