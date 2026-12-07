# Spec Delta

## ADDED Requirements

### Requirement: Cuenta desactivada
Una cuenta desactivada MUST NOT poder iniciar sesión, y el inicio de sesión MUST responder lo mismo que para cualquier credencial no válida. En cada petición autenticada, la API MUST rechazar como no autenticada a una cuenta desactivada, aunque su token siga vigente.

#### Scenario: Inicio de sesión de una cuenta desactivada
- **WHEN** alguien intenta iniciar sesión con el correo y la contraseña correcta de una cuenta desactivada
- **THEN** la API lo rechaza con la misma respuesta que para credenciales no válidas, sin revelar que la cuenta existe ni que está desactivada

#### Scenario: Sesión abierta de una cuenta desactivada
- **WHEN** una cuenta se desactiva y hace una petición con un token vigente
- **THEN** la API rechaza la petición como no autenticada
